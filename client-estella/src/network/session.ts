import { BrotliUnavailableError, decodeChunk } from "./chunk.js";
import type { ChunkDecoder } from "./chunk.js";
import {
    blockIndex, CHUNK_BYTES, chunkKey, chunkOf, decodeServer, encodeAsk, encodeEdit, encodeLogin,
    encodePosition, MAX_SERVER_BYTES,
} from "./protocol.js";
import type { BlockPosition, Point, ServerMessage } from "./protocol.js";

export type ConnectionState = "stopped" | "connecting" | "awaiting-welcome" | "ready" | "retrying" | "failed";

/**
 * Why the session gave up. Set with state "failed"; a later start() clears it and tries again.
 * `code` is the R1 close code, or 0 for a local failure (Brotli WASM could not be loaded).
 */
export interface SessionFailure { code: number; reason: string }

interface Options {
    url: string;
    player: number;
    name: string;
    socketFactory?: (url: string) => WebSocket;
    decodeChunk?: ChunkDecoder;
    onMessage?: (message: ServerMessage) => void;
}

const MAX_QUEUE_BYTES = 8 * 1024 * 1024;
const MAX_PENDING_EDITS = 1024;
const MAX_LOADED_CHUNKS = 256;
const FIRST_RETRY_MS = 250;
const MAX_RETRY_MS = 4000;
// After a Welcome, R1 may still hold the previous connection of this player (a half-open socket is only
// noticed when its send queue fills), so "already online" can be transient. Five refusals in a row span
// about 7.75 s of backoff (250 + 500 + 1000 + 2000 + 4000 ms) before the session gives up.
const MAX_REFUSALS_AFTER_WELCOME = 5;

/**
 * R1 close frames that retrying cannot fix (R1-PROTOKOLL.md, WebSocketGate.cs, GameServer.cs).
 * "login refused" covers a wrong key, an invalid id or name, and a player who is already online.
 */
function isPermanent(code: number, reason: string, welcomed: boolean, refusals: number) {
    if (code === 1003 || code === 1009) return true; // binary only / message too big: client bug
    if (code !== 1008) return false;
    if (reason === "disconnected") return true;       // ten malformed messages: client bug
    if (reason !== "login refused") return false;     // "too slow", "login expected": transient
    return !welcomed || refusals >= MAX_REFUSALS_AFTER_WELCOME;
}

export class EstellaSession {
    private socket?: WebSocket;
    private retry?: ReturnType<typeof setTimeout>;
    private welcomeTimeout?: ReturnType<typeof setTimeout>;
    private retryDelay = FIRST_RETRY_MS;
    private welcomed = false;
    private refusals = 0;
    private lastId?: number;
    private readonly pending = new Map<number, Uint8Array<ArrayBuffer>>();
    private readonly login: Uint8Array<ArrayBuffer>;
    private readonly decoder: ChunkDecoder;
    private connectionState: ConnectionState = "stopped";

    get state() { return this.connectionState; }
    get pendingCount() { return this.pending.size; }
    lastError?: string;
    failure?: SessionFailure;
    tick = 0n;
    position: Point = { x: 0, z: 0 };
    readonly chunks = new Map<string, Uint16Array>();
    readonly players = new Map<number, Point>();
    readonly npcs = new Map<number, Point>();
    readonly names = new Map<number, { job: number; name: string }>();
    readonly inventory = new Map<number, number>();

    private readonly options: Options;

    constructor(options: Options) {
        this.options = { ...options };
        this.login = encodeLogin(options.player, options.name);
        this.decoder = options.decodeChunk ?? decodeChunk;
    }

    /** Connects, or after "failed" tries again. Each start begins with a fresh backoff. */
    start() {
        if (this.state !== "stopped" && this.state !== "failed") return;
        this.retryDelay = FIRST_RETRY_MS;
        this.welcomed = false;
        this.refusals = 0;
        this.failure = undefined;
        this.connect();
    }

    stop() {
        this.halt("stopped");
    }

    private halt(state: "stopped" | "failed") {
        clearTimeout(this.retry);
        clearTimeout(this.welcomeTimeout);
        const socket = this.socket;
        this.socket = undefined;
        this.connectionState = state;
        this.retryDelay = FIRST_RETRY_MS;
        socket?.close();
    }

    getBlock(position: BlockPosition) {
        return this.chunks.get(chunkKey(chunkOf(position)))?.[blockIndex(position)];
    }

    move(x: number, z: number) {
        if (this.state === "ready") this.send(encodePosition(x, z));
    }

    ask(npc: number, question: string) {
        if (this.state === "ready") this.send(encodeAsk(npc, question));
    }

    edit(kind: 0 | 1, position: BlockPosition, block = 0) {
        if (this.lastId === undefined) throw new Error("Wait for the first Welcome before editing");
        if (this.pending.size >= MAX_PENDING_EDITS) throw new RangeError("Too many pending R1 edits");
        const id = this.lastId + 1;
        const packet = encodeEdit({ ...position, id, kind, block });
        this.lastId = id;
        this.pending.set(id, packet);
        if (this.state === "ready") this.send(packet);
        return id;
    }

    private send(packet: Uint8Array<ArrayBuffer>) {
        const socket = this.socket;
        if (!socket) return;
        try {
            if (socket.readyState !== 1 || socket.bufferedAmount > MAX_QUEUE_BYTES) {
                this.drop(socket, "R1 socket unavailable or outbound buffer full");
                return;
            }
            socket.send(packet);
        } catch (error) {
            this.drop(socket, String(error));
        }
    }

    private scheduleRetry(reason: string) {
        this.lastError = reason;
        this.connectionState = "retrying";
        this.retry = setTimeout(() => this.connect(), this.retryDelay);
        this.retryDelay = Math.min(this.retryDelay * 2, MAX_RETRY_MS);
    }

    private closed(socket: WebSocket, code: number, reason: string) {
        if (this.socket !== socket) return;
        if (code === 1008 && reason === "login refused") this.refusals++;
        if (!isPermanent(code, reason, this.welcomed, this.refusals)) {
            this.drop(socket, reason || "R1 socket closed (" + code + ")");
            return;
        }
        this.fail(socket, code, reason || "R1 socket closed (" + code + ")");
    }

    private fail(socket: WebSocket, code: number, reason: string) {
        if (this.socket !== socket) return;
        this.lastError = reason;
        this.failure = { code, reason };
        this.halt("failed");
    }

    private drop(socket: WebSocket, reason: string) {
        if (this.socket !== socket) return;
        this.socket = undefined;
        clearTimeout(this.welcomeTimeout);
        socket.close();
        this.scheduleRetry(reason);
    }

    private connect() {
        this.connectionState = "connecting";
        let socket: WebSocket;
        try {
            socket = this.options.socketFactory?.(this.options.url) ?? new WebSocket(this.options.url);
        } catch (error) {
            this.scheduleRetry(String(error));
            return;
        }
        this.socket = socket;
        socket.binaryType = "arraybuffer";
        let queue = Promise.resolve();
        let queuedBytes = 0;
        let queuedMessages = 0;
        this.welcomeTimeout = setTimeout(() => this.drop(socket, "R1 Welcome timed out"), 10000);

        socket.onopen = () => {
            if (this.socket !== socket) return;
            this.connectionState = "awaiting-welcome";
            this.send(this.login);
        };
        socket.onclose = (event) => this.closed(socket, event.code, event.reason);
        socket.onerror = () => this.drop(socket, "R1 WebSocket error");
        socket.onmessage = ({ data }) => {
            if (this.socket !== socket) return;
            if (!(data instanceof ArrayBuffer) || !data.byteLength || data.byteLength > MAX_SERVER_BYTES ||
                queuedBytes + data.byteLength > MAX_QUEUE_BYTES || queuedMessages >= 1024) {
                this.drop(socket, "Invalid R1 frame or inbound queue full");
                return;
            }
            queuedBytes += data.byteLength;
            queuedMessages++;
            queue = queue.then(async () => {
                if (this.socket === socket) await this.receive(socket, new Uint8Array(data));
            }).catch(error => {
                // A decoder that cannot load fails on every reconnect (each Welcome resets the backoff), so
                // retrying would only hammer the server; give up instead (R2 acceptance, Chromium run A).
                if (error instanceof BrotliUnavailableError) this.fail(socket, 0, error.message);
                else this.drop(socket, String(error));
            }).finally(() => {
                queuedBytes -= data.byteLength;
                queuedMessages--;
            });
        };
    }

    private async receive(socket: WebSocket, packet: Uint8Array) {
        const message = decodeServer(packet);
        if (message.type === 10) {
            if (this.state !== "awaiting-welcome" || message.player !== this.options.player ||
                message.lastCommandId < 0) throw new Error("Unexpected R1 Welcome");
            this.lastId = Math.max(this.lastId ?? 0, message.lastCommandId);
            this.position = { x: message.x, z: message.z };
            this.tick = message.tick;
            this.chunks.clear();
            this.players.clear();
            this.npcs.clear();
            this.names.clear();
            this.inventory.clear();
            clearTimeout(this.welcomeTimeout);
            this.retryDelay = FIRST_RETRY_MS;
            this.welcomed = true;
            this.refusals = 0;
            this.connectionState = "ready";
            for (const edit of this.pending.values()) {
                this.send(edit);
                if (this.socket !== socket) return;
            }
        } else {
            if (this.state !== "ready") throw new Error("Expected R1 Welcome");
            switch (message.type) {
                case 11: {
                    const blocks = await this.decoder(message.compressed);
                    if (this.socket !== socket) return;
                    if (blocks.length !== CHUNK_BYTES / 2) throw new RangeError("Invalid R1 chunk size");
                    const key = chunkKey(message.position);
                    if (this.chunks.size >= MAX_LOADED_CHUNKS && !this.chunks.has(key)) {
                        throw new RangeError("R1 loaded chunk limit exceeded");
                    }
                    this.chunks.set(key, blocks);
                    break;
                }
                case 12:
                    this.chunks.delete(chunkKey(message.position));
                    break;
                case 13:
                    this.tick = message.tick;
                    for (const edit of message.edits) {
                        const blocks = this.chunks.get(chunkKey(chunkOf(edit)));
                        if (blocks) blocks[blockIndex(edit)] = edit.block;
                    }
                    break;
                case 14:
                    this.pending.delete(message.id);
                    break;
                case 15:
                    this.tick = message.tick;
                    this.players.clear();
                    this.npcs.clear();
                    for (const player of message.players) this.players.set(player.id, player);
                    for (const npc of message.npcs) this.npcs.set(npc.id, npc);
                    this.position = this.players.get(this.options.player) ?? this.position;
                    break;
                case 16:
                    for (const item of message.names) this.names.set(item.id, item);
                    break;
                case 17:
                    this.inventory.clear();
                    for (const item of message.items) this.inventory.set(item.block, item.count);
                    break;
            }
        }
        this.options.onMessage?.(message);
    }
}
