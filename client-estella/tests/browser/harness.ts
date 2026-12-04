// Page script for tests/browser/run.mjs: production EstellaSession + default (embedded) Brotli decoder
// against R1 at ws://127.0.0.1:17778/ (estella-bridge.ps1). CLIENT is replaced by run.mjs.
import { EstellaSession } from "CLIENT/src/network/session.ts";
import { decodeChunk } from "CLIENT/src/network/chunk.ts";

const report: Record<string, unknown> = { origin: location.origin, ua: navigator.userAgent };
const send = () => fetch("/result", { method: "POST", body: JSON.stringify(report) });
window.addEventListener("error", e => { report.windowError = String(e.message); });
const welcomes: unknown[] = [];
const session = new EstellaSession({
    url: "ws://127.0.0.1:17778/", player: 2, name: "EdgeProbe", decodeChunk,
    onMessage(m) { if (m.type === 10) welcomes.push({ player: m.player, lastCommandId: m.lastCommandId, tick: String(m.tick) }); },
});
session.start();
const t0 = performance.now();
const tick = () => {
    const done = session.chunks.size >= 98 || session.state === "failed" || performance.now() - t0 > 15000;
    if (!done) { setTimeout(tick, 100); return; }
    let solid = 0;
    for (const blocks of session.chunks.values()) for (const b of blocks) if (b) solid++;
    Object.assign(report, { state: session.state, welcomes, chunks: session.chunks.size, solidBlocks: solid,
        tick: String(session.tick), lastError: session.lastError ?? null, ms: Math.round(performance.now() - t0) });
    session.stop();
    send();
};
tick();
