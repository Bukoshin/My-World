import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import { setImmediate, setTimeout } from "node:timers/promises";
import {
    decodeServer, encodeAsk, encodeEdit, encodeLogin, encodePosition,
} from "../dist/src/network/protocol.js";
import { EstellaSession } from "../dist/src/network/session.js";

const { clientToServer: vectors } = JSON.parse(readFileSync(new URL("./r1-vectors.json", import.meta.url)));
const bytes = hex => Buffer.from(hex, "hex");

test("client encoders match the shared R1 C# vectors", () => {
    const { login, position, edit, ask } = vectors;
    for (const [actual, expected] of [
        [encodeLogin(login.fields.player, login.fields.name), login.hex],
        [encodePosition(position.fields.x, position.fields.z), position.hex],
        [encodeEdit({ ...edit.fields, kind: 0 }), edit.hex],
        [encodeAsk(ask.fields.npc, ask.fields.question), ask.hex],
    ]) assert.deepEqual(Buffer.from(actual), bytes(expected));
    assert.deepEqual(Buffer.from(encodeAsk(1, "é")), bytes("03010000000300c3a9"));
    assert.throws(() => encodeEdit({ ...edit.fields, kind: 1, y: 32768 }), RangeError);
});

const welcome = "0a070000000900000000000000000000000100000000002000";
const chunk = "0bffff00000000010001";
const unload = "0cffff00000000";
const delta = "0d02000000000020000100ffffffff0000000000003412";
const ack = "0e0a0000000300";

test("all server layouts require exact lengths and preserve signed coordinates and int64 ticks", () => {
    const position = { x: -1, y: 0, z: 0 };
    for (const [hex, expected] of [
        [welcome, { type: 10, player: 7, lastCommandId: 9, x: 0, z: 0, tick: 9007199254740993n }],
        [chunk, { type: 11, position, compressed: bytes("01") }],
        [unload, { type: 12, position }],
        [delta, { type: 13, tick: 9007199254740994n, edits: [{ ...position, block: 0x1234 }] }],
        [ack, { type: 14, id: 10, flags: 3, error: 0 }],
        ["0f010000000000000001070000000000803f000000c00100eb030000ffff0080", {
            type: 15, tick: 1n, players: [{ id: 7, x: 1, z: -2 }], npcs: [{ id: 1003, x: -1, z: -32768 }],
        }],
        ["100100eb030000020300c3a9", { type: 16, names: [{ id: 1003, job: 2, name: "é" }] }],
        ["1101000200ff000000", { type: 17, items: [{ block: 2, count: 255 }] }],
        ["12eb030000020041", { type: 18, npc: 1003, text: "A" }],
    ]) {
        const packet = bytes(hex);
        assert.deepEqual(decodeServer(packet), expected);
        for (let length = 0; length < packet.length; length++) {
            assert.throws(() => decodeServer(packet.subarray(0, length)), RangeError);
        }
        assert.throws(() => decodeServer(Buffer.concat([packet, bytes("00")])), RangeError);
    }
    assert.throws(() => decodeServer(bytes("ff")), RangeError);
    assert.throws(() => decodeServer(bytes("12eb0300000200ff")), TypeError);
});

class FakeSocket {
    readyState = 1;
    bufferedAmount = 0;
    sent = [];
    send(data) { this.sent.push(Buffer.from(data)); }
    close() { this.readyState = 3; }
    receive(hex) {
        this.onmessage({ data: Uint8Array.from(bytes(hex)).buffer });
    }
}

async function until(condition) {
    for (let i = 0; i < 200; i++) {
        if (condition()) return;
        await setTimeout(5);
    }
    assert.fail("Timed out waiting for the session");
}

test("serializes chunk decode, replays pending edits in order and resets on Welcome", async t => {
    const sockets = [];
    let finishChunk;
    const session = new EstellaSession({
        url: "ws://localhost:7778/",
        player: 7,
        name: "Vec",
        socketFactory: () => {
            const socket = new FakeSocket();
            sockets.push(socket);
            return socket;
        },
        decodeChunk: () => new Promise(resolve => { finishChunk = resolve; }),
    });
    t.after(() => session.stop());
    session.start();
    const [first] = sockets;
    first.onopen();
    assert.equal(first.sent[0].toString("hex"), vectors.login.hex.toLowerCase());
    session.move(1, 2);
    assert.equal(first.sent.length, 1);
    first.receive(welcome);
    await until(() => session.state === "ready");
    first.receive(chunk);
    first.receive(delta);
    await until(() => finishChunk);
    const target = { x: -1, y: 0, z: 0 };
    assert.equal(session.getBlock(target), undefined);
    finishChunk(new Uint16Array(32768));
    await until(() => session.getBlock(target) === 0x1234);
    assert.equal(session.tick, 9007199254740994n);

    assert.equal(session.edit(0, target), 10);
    assert.equal(session.edit(0, target), 11);
    assert.equal(session.edit(1, target, 8), 12);
    first.receive(ack);
    await until(() => session.pendingCount === 2);
    first.onclose({ code: 1006 });
    await until(() => sockets.length === 2);
    const second = sockets[1];
    second.onopen();
    second.receive(welcome.replace("09000000", "64000000"));
    await until(() => session.state === "ready");
    assert.equal(session.getBlock(target), undefined);
    assert.deepEqual(second.sent.slice(1), first.sent.slice(2));
    assert.equal(session.edit(0, target), 101);

    finishChunk = undefined;
    second.receive(chunk);
    second.receive(unload);
    await until(() => session.state === "ready" && finishChunk !== undefined);
    await setImmediate();
    finishChunk(new Uint16Array(32768));
    await setImmediate();
    assert.equal(session.chunks.size, 0);
    second.receive("0e");
    await until(() => session.state === "retrying");
    assert.match(session.lastError, /Truncated/);
});

// Retry timing under node:test mock timers: each retry is a synchronous socketFactory call from a timer.
function timedSession(t) {
    t.mock.timers.enable({ apis: ["setTimeout"] });
    const sockets = [];
    const session = new EstellaSession({
        url: "ws://localhost:7778/",
        player: 7,
        name: "Vec",
        socketFactory: () => {
            const socket = new FakeSocket();
            sockets.push(socket);
            return socket;
        },
        decodeChunk: async () => new Uint16Array(32768),
    });
    t.after(() => session.stop());
    const flush = async () => { for (let i = 0; i < 5; i++) await setImmediate(); };
    const welcomeOn = async socket => {
        socket.onopen();
        socket.receive(welcome);
        await flush();
        assert.equal(session.state, "ready");
    };
    const close = (socket, code, reason = "") => socket.onclose({ code, reason });
    return { session, sockets, welcomeOn, close };
}

test("a refused first login and protocol violations are permanent, transient closes retry", async t => {
    const { session, sockets, welcomeOn, close } = timedSession(t);
    session.start();
    sockets[0].onopen();
    close(sockets[0], 1008, "login refused");
    assert.equal(session.state, "failed");
    assert.deepEqual(session.failure, { code: 1008, reason: "login refused" });
    t.mock.timers.tick(60000);
    assert.equal(sockets.length, 1, "no retry after a permanent failure");

    session.start();
    assert.equal(sockets.length, 2, "start() after failed connects again");
    assert.equal(session.failure, undefined);
    await welcomeOn(sockets[1]);
    for (const [code, reason, permanent] of [
        [1006, "", false], [1008, "too slow", false], [1008, "login expected", false], [1000, "bye", false],
        [1003, "binary only", true], [1009, "message too big", true], [1008, "disconnected", true],
    ]) {
        const socket = sockets.at(-1);
        close(socket, code, reason);
        assert.equal(session.state, permanent ? "failed" : "retrying", code + " " + reason);
        if (permanent) session.start();
        else t.mock.timers.tick(250);
        assert.notEqual(sockets.at(-1), socket);
        await welcomeOn(sockets.at(-1));
    }
});

test("after a Welcome, login refusals are retried a bounded number of times", async t => {
    const { session, sockets, welcomeOn, close } = timedSession(t);
    session.start();
    await welcomeOn(sockets[0]);
    close(sockets[0], 1006);
    // The server may still count the old connection as online: four refusals retry, a Welcome resets.
    for (const delay of [250, 500, 1000, 2000]) {
        t.mock.timers.tick(delay);
        sockets.at(-1).onopen();
        close(sockets.at(-1), 1008, "login refused");
        assert.equal(session.state, "retrying");
    }
    t.mock.timers.tick(4000);
    await welcomeOn(sockets.at(-1));
    close(sockets.at(-1), 1006);
    for (const delay of [250, 500, 1000, 2000, 4000]) {
        t.mock.timers.tick(delay);
        sockets.at(-1).onopen();
        close(sockets.at(-1), 1008, "login refused");
    }
    assert.equal(session.state, "failed", "the fifth refusal in a row is permanent");
    assert.equal(session.lastError, "login refused");
    const count = sockets.length;
    t.mock.timers.tick(60000);
    assert.equal(sockets.length, count);
});

test("stop() and start() reset the reconnect backoff", async t => {
    const { session, sockets, close } = timedSession(t);
    session.start();
    for (const delay of [250, 500, 1000, 2000]) {
        close(sockets.at(-1), 1006);
        t.mock.timers.tick(delay);
    }
    close(sockets.at(-1), 1006);
    t.mock.timers.tick(3999);
    const grown = sockets.length;
    session.stop();
    assert.equal(session.state, "stopped");
    t.mock.timers.tick(60000);
    assert.equal(sockets.length, grown, "stop() cancels the pending retry");

    session.start();
    close(sockets.at(-1), 1006);
    t.mock.timers.tick(249);
    assert.equal(sockets.length, grown + 1);
    t.mock.timers.tick(1);
    assert.equal(sockets.length, grown + 2, "first retry after stop/start is 250 ms again");
});

test("a Brotli WASM that cannot load fails the session instead of reconnecting on every Welcome", async t => {
    const { BrotliUnavailableError } = await import("../dist/src/network/chunk.js");
    t.mock.timers.enable({ apis: ["setTimeout"] });
    const sockets = [];
    const session = new EstellaSession({
        url: "ws://localhost:7778/", player: 7, name: "Vec",
        socketFactory: () => { const socket = new FakeSocket(); sockets.push(socket); return socket; },
        decodeChunk: async () => { throw new BrotliUnavailableError(new Error("404")); },
    });
    t.after(() => session.stop());
    session.start();
    sockets[0].onopen();
    sockets[0].receive(welcome);
    sockets[0].receive(chunk);
    for (let i = 0; i < 10; i++) await setImmediate();
    assert.equal(session.state, "failed");
    assert.equal(session.failure.code, 0);
    assert.match(session.lastError, /Brotli WASM unavailable/);
    t.mock.timers.tick(60000);
    assert.equal(sockets.length, 1, "no reconnect storm");
});
