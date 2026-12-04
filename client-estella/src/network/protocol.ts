export const CHUNK_BYTES = 65536;
export const MAX_SERVER_BYTES = 1024 * 1024;

export interface Point { x: number; z: number }
export interface BlockPosition extends Point { y: number }
export interface Edit extends BlockPosition { id: number; kind: 0 | 1; block: number }
export interface Delta extends BlockPosition { block: number }

const utf8 = new TextEncoder();
const text = new TextDecoder("utf-8", { fatal: true, ignoreBOM: true });

function stringBytes(value: string, limit: number): Uint8Array<ArrayBuffer> {
    if (value.length > limit || value !== text.decode(utf8.encode(value))) {
        throw new RangeError("Invalid protocol string");
    }
    const bytes = utf8.encode(value);
    const result = new Uint8Array(2 + bytes.length);
    new DataView(result.buffer).setUint16(0, bytes.length ? bytes.length + 1 : 0, true);
    result.set(bytes, 2);
    return result;
}

function integer(value: number, min: number, max: number) {
    if (!Number.isInteger(value) || value < min || value > max) throw new RangeError("Invalid protocol integer");
    return value;
}

const i32 = (value: number) => integer(value, -2147483648, 2147483647);

export function encodeLogin(player: number, name: string): Uint8Array<ArrayBuffer> {
    integer(player, 1, 999);
    if (!name.length) throw new RangeError("Missing player name");
    const key = stringBytes("unwritten-realms-slice-1", 64);
    const label = stringBytes(name, 32);
    const result = new Uint8Array(key.length + 4 + label.length);
    result.set(key);
    new DataView(result.buffer).setInt32(key.length, player, true);
    result.set(label, key.length + 4);
    return result;
}

export function encodePosition(x: number, z: number): Uint8Array<ArrayBuffer> {
    if (!Number.isFinite(Math.fround(x)) || !Number.isFinite(Math.fround(z))) throw new RangeError("Invalid position");
    const view = new DataView(new ArrayBuffer(9));
    view.setUint8(0, 1);
    view.setFloat32(1, x, true);
    view.setFloat32(5, z, true);
    return new Uint8Array(view.buffer);
}

export function encodeEdit(edit: Edit): Uint8Array<ArrayBuffer> {
    const view = new DataView(new ArrayBuffer(18));
    view.setUint8(0, 2);
    view.setInt32(1, integer(edit.id, 1, 2147483647), true);
    view.setUint8(5, integer(edit.kind, 0, 1));
    view.setInt32(6, i32(edit.x), true);
    view.setInt16(10, integer(edit.y, -32768, 32767), true);
    view.setInt32(12, i32(edit.z), true);
    view.setUint16(16, integer(edit.block, 0, 65535), true);
    return new Uint8Array(view.buffer);
}

export function encodeAsk(npc: number, question: string): Uint8Array<ArrayBuffer> {
    const label = stringBytes(question, 400);
    const result = new Uint8Array(5 + label.length);
    result[0] = 3;
    new DataView(result.buffer).setInt32(1, i32(npc), true);
    result.set(label, 5);
    return result;
}

class Reader {
    private offset = 0;
    private readonly view: DataView;

    private readonly packet: Uint8Array;

    constructor(packet: Uint8Array) {
        this.packet = packet;
        this.view = new DataView(packet.buffer, packet.byteOffset, packet.byteLength);
    }

    private take(size: number) {
        const start = this.offset;
        this.offset += size;
        if (this.offset > this.packet.length) throw new RangeError("Truncated R1 packet");
        return start;
    }

    u8() { return this.view.getUint8(this.take(1)); }
    u16() { return this.view.getUint16(this.take(2), true); }
    i16() { return this.view.getInt16(this.take(2), true); }
    i32() { return this.view.getInt32(this.take(4), true); }
    i64() { return this.view.getBigInt64(this.take(8), true); }
    f32() { return this.view.getFloat32(this.take(4), true); }

    bytes(size: number) {
        const start = this.take(size);
        return this.packet.subarray(start, this.offset);
    }

    string(limit: number) {
        const length = this.u16();
        const value = text.decode(this.bytes(Math.max(0, length - 1)));
        if (value.length > limit) throw new RangeError("R1 string too long");
        return value;
    }

    list<T>(count: number, minSize: number, read: () => T) {
        if (count * minSize > this.packet.length - this.offset) throw new RangeError("Truncated R1 list");
        return Array.from({ length: count }, read);
    }

    chunkPosition() { return { x: this.i16(), y: this.i16(), z: this.i16() }; }

    exact<T>(message: T): T {
        if (this.offset !== this.packet.length) throw new RangeError("Trailing bytes in R1 packet");
        return message;
    }
}

export function decodeServer(packet: Uint8Array) {
    if (packet.byteLength > MAX_SERVER_BYTES) throw new RangeError("R1 packet too large");
    const r = new Reader(packet);
    const type = r.u8();
    switch (type) {
        case 10:
            return r.exact({ type, player: r.i32(), lastCommandId: r.i32(), x: r.f32(), z: r.f32(), tick: r.i64() } as const);
        case 11:
            return r.exact({ type, position: r.chunkPosition(), compressed: r.bytes(r.u16()) } as const);
        case 12:
            return r.exact({ type, position: r.chunkPosition() } as const);
        case 13:
            return r.exact({ type, tick: r.i64(), edits: r.list(r.u16(), 12, () => ({
                x: r.i32(), y: r.i16(), z: r.i32(), block: r.u16(),
            })) } as const);
        case 14:
            return r.exact({ type, id: r.i32(), flags: r.u8(), error: r.u8() } as const);
        case 15:
            return r.exact({ type, tick: r.i64(), players: r.list(r.u8(), 12, () => ({
                id: r.i32(), x: r.f32(), z: r.f32(),
            })), npcs: r.list(r.u16(), 8, () => ({ id: r.i32(), x: r.i16(), z: r.i16() })) } as const);
        case 16:
            return r.exact({ type, names: r.list(r.u16(), 7, () => ({
                id: r.i32(), job: r.u8(), name: r.string(32),
            })) } as const);
        case 17:
            return r.exact({ type, items: r.list(r.u16(), 6, () => ({ block: r.u16(), count: r.i32() })) } as const);
        case 18:
            return r.exact({ type, npc: r.i32(), text: r.string(400) } as const);
        default:
            throw new RangeError("Unknown R1 server message");
    }
}

export type ServerMessage = ReturnType<typeof decodeServer>;

export function chunkKey({ x, y, z }: BlockPosition) {
    return [x, y, z].join(",");
}

export function chunkOf({ x, y, z }: BlockPosition) {
    return { x: x >> 5, y: y >> 5, z: z >> 5 };
}

export function blockIndex({ x, y, z }: BlockPosition) {
    return (x & 31) + 32 * ((z & 31) + 32 * (y & 31));
}
