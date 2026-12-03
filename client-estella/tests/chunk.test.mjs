import assert from "node:assert/strict";
import test from "node:test";
import { brotliCompressSync } from "node:zlib";
import { decodeChunk } from "../dist/src/network/chunk.js";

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
