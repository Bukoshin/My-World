import assert from "node:assert/strict";
import { execFile, spawn } from "node:child_process";
import { access, mkdir, mkdtemp, readFile, rm } from "node:fs/promises";
import { networkInterfaces } from "node:os";
import { join, resolve } from "node:path";
import test from "node:test";
import { setTimeout } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";

const exec = promisify(execFile);
const sha = "185b106c86906059eec47c1fd03bef26722131aa";
const dist = new URL("../dist/", import.meta.url);

async function waitFor(probe, description, timeout = 20000) {
    const until = Date.now() + timeout;
    while (Date.now() < until) {
        const value = probe();
        if (value) return value;
        await setTimeout(25);
    }
    assert.fail("Timed out: " + (typeof description === "function" ? description() : description));
}

function launch(dll, cwd, db) {
    const child = spawn("dotnet", [dll, "serve", db, "0", "--ws=0"], { cwd, windowsHide: true });
    let log = "";
    child.stdout.on("data", data => { log += data; });
    child.stderr.on("data", data => { log += data; });
    const exited = new Promise(resolveExit => {
        child.once("error", error => { log += error.message; resolveExit(); });
        child.once("close", resolveExit);
    });
    return {
        async ports() {
            return waitFor(() => {
                if (child.exitCode !== null || !child.pid) assert.fail(log);
                const udp = Number(/Das Tal: port (\d+)/.exec(log)?.[1]);
                const ws = Number(/WebSocket: ws:\/\/127\.0\.0\.1:(\d+)\//.exec(log)?.[1]);
                return udp && ws && { udp, ws };
            }, "R1 startup", 10000);
        },
        async stop() {
            if (child.exitCode === null && child.signalCode === null) child.kill();
            await exited;
        },
    };
}

test("two Estella clients share and recover a committed R1 edit; UDP still connects", {
    timeout: 100000,
}, async t => {
    const { R1_BIND, R1_SERVER_DIR, R1_SERVER_DLL, R1_SHA } = process.env;
    assert.equal(R1_BIND, "127.0.0.1");
    assert.equal(R1_SHA, sha);
    assert.ok(R1_SERVER_DIR && R1_SERVER_DLL, "Set R1_SERVER_DIR and R1_SERVER_DLL");
    const cwd = resolve(R1_SERVER_DIR);
    const dll = resolve(R1_SERVER_DLL);
    assert.equal(dll, join(cwd, "src", "World.Server", "bin", "Release", "net8.0", "World.Server.dll"));
    const { stdout } = await exec("git", ["-c", "safe.directory=" + cwd.replaceAll("\\", "/"), "rev-parse", "HEAD"], { cwd });
    assert.equal(stdout.trim(), sha);
    assert.deepEqual(
        await readFile(new URL("./r1-vectors.json", import.meta.url)),
        await readFile(join(cwd, "docs", "estella", "r1-vectors.json")),
    );
    await access(dll);
    // R1 serve has no UDP bind option. Do not start it on a networked host.
    assert.ok(Object.values(networkInterfaces()).flat().every(address => address.internal),
        "Use an isolated network environment with loopback only: R1 UDP binds all interfaces");
    const { EstellaSession } = await import("../dist/src/network/session.js");
    assert.equal(typeof WebSocket, "function", "Node.js with native WebSocket is required");

    await mkdir(dist, { recursive: true });
    const dir = await mkdtemp(fileURLToPath(new URL("r1-", dist)));
    const db = join(dir, "world.db");
    const clients = [];
    let server;
    t.after(async () => {
        for (const client of clients) client.stop();
        await server?.stop();
        await rm(dir, { recursive: true, force: true });
    });

    function connect(player, port) {
        const acks = new Map();
        const client = new EstellaSession({
            url: "ws://127.0.0.1:" + port + "/",
            player,
            name: "Estella" + player,
            onMessage(message) { if (message.type === 14) acks.set(message.id, message); },
        });
        clients.push(client);
        client.start();
        return { client, acks };
    }

    server = launch(dll, cwd, db);
    const { ws, udp } = await server.ports();
    const { client: a, acks } = connect(1, ws);
    const { client: b } = connect(2, ws);
    await waitFor(() => a.chunks.size >= 98 && b.chunks.size >= 98 &&
        a.players.has(2) && b.players.has(1), () => [a.lastError, b.lastError].join(", "));
    const x = Math.round(a.position.x) + 2;
    const z = Math.round(a.position.z);
    const target = Array.from({ length: 64 }, (_, i) => ({ x, y: 63 - i, z }))
        .find(p => { const block = a.getBlock(p); return block && block !== 5; });
    assert.ok(target, "Expected mineable ground near spawn");
    assert.equal(a.getBlock(target), b.getBlock(target));

    const id = a.edit(0, target);
    const ack = await waitFor(() => acks.get(id), "committed edit Ack");
    assert.equal(ack.flags & 1, 1, JSON.stringify(ack));
    await waitFor(() => a.getBlock(target) === 0 && b.getBlock(target) === 0, "edit visible to both clients");

    // R1's own UDP client must join this same running server and receive NPC state.
    await exec("dotnet", [dll, "netbench", "127.0.0.1", String(udp), String(ws), "1"], { cwd, timeout: 20000 });

    a.stop();
    b.stop();
    await server.stop();
    server = launch(dll, cwd, db);
    const restarted = await server.ports();
    const { client: restored, acks: restoredAcks } = connect(1, restarted.ws);
    await waitFor(() => restored.chunks.size >= 98, "restarted server chunk stream");
    assert.equal(restored.getBlock(target), 0);
    assert.equal([...restored.inventory.values()].reduce((sum, count) => sum + count, 0), 1);
    const next = restored.edit(0, target);
    assert.ok(next > id);
    const rejected = await waitFor(() => restoredAcks.get(next), "Ack after restart");
    assert.equal(rejected.flags & 1, 0);
    assert.equal(rejected.error, 3);
});
