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
