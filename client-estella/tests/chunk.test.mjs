import assert from "node:assert/strict";
import test from "node:test";
import { brotliCompressSync } from "node:zlib";
import { decodeChunk } from "./brotli-node.mjs";

test("Brotli decodes exactly one 65536-byte LE chunk and rejects invalid output", async () => {
    const raw = Buffer.alloc(65536);
    raw.writeUInt16LE(0x1234, 0);
    raw.writeUInt16LE(0xfedc, raw.length - 2);
    const compressed = brotliCompressSync(raw);
    const blocks = await decodeChunk(compressed);
    assert.equal(blocks.length, 32768);
    assert.equal(blocks[0], 0x1234);
    assert.equal(blocks.at(-1), 0xfedc);

    for (const malformed of [
        Buffer.from([255, 255]),
        compressed.subarray(0, compressed.length - 1),
        Buffer.concat([compressed, Buffer.from([0])]),
        brotliCompressSync(Buffer.alloc(65535)),
        brotliCompressSync(Buffer.alloc(65537)),
    ]) await assert.rejects(() => decodeChunk(malformed));
});

test("the default decoder uses the embedded brotli-wasm bytes, identical to the installed package", async () => {
    const { createHash } = await import("node:crypto");
    const { readFile } = await import("node:fs/promises");
    const { decodeChunk: embeddedDecoder } = await import("../dist/src/network/chunk.js");
    const { BROTLI_WASM_SHA256, BROTLI_WASM_VERSION } = await import("../dist/src/network/brotli-wasm.generated.js");
    const installed = new URL("../node_modules/brotli-wasm/", import.meta.url);
    const wasm = await readFile(new URL("pkg.web/brotli_wasm_bg.wasm", installed));
    assert.equal(BROTLI_WASM_SHA256, createHash("sha256").update(wasm).digest("hex"), "rerun npm install (postinstall)");
    assert.equal(BROTLI_WASM_VERSION, JSON.parse(await readFile(new URL("package.json", installed), "utf8")).version);

    const raw = Buffer.alloc(65536);
    raw.writeUInt16LE(0xbeef, 2);
    const blocks = await embeddedDecoder(brotliCompressSync(raw));
    assert.equal(blocks[1], 0xbeef);
    assert.deepEqual(blocks, await decodeChunk(brotliCompressSync(raw)));
});

test("a Brotli loader failure is reported as BrotliUnavailableError and retried on the next chunk", async () => {
    const { BrotliUnavailableError, createChunkDecoder } = await import("../dist/src/network/chunk.js");
    const { loadBrotliForNode } = await import("./brotli-node.mjs");
    let calls = 0;
    const decoder = createChunkDecoder(() => (++calls === 1 ? Promise.reject(new Error("404")) : loadBrotliForNode()));
    await assert.rejects(() => decoder(brotliCompressSync(Buffer.alloc(65536))), BrotliUnavailableError);
    assert.equal((await decoder(brotliCompressSync(Buffer.alloc(65536)))).length, 32768);
    assert.equal(calls, 2);
});
