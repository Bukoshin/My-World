import { CHUNK_BYTES } from "./protocol.js";

export type ChunkDecoder = (compressed: Uint8Array) => Promise<Uint16Array>;

export const decodeChunk: ChunkDecoder = async (compressed) => {
    const { default: ready } = await import("brotli-wasm");
    const brotli = await ready;
    const stream = new brotli.DecompressStream();
    try {
        const result = stream.decompress(compressed, CHUNK_BYTES);
        const bytes = result.buf;
        if (result.code !== brotli.BrotliStreamResultCode.ResultSuccess ||
            result.input_offset !== compressed.length || bytes.byteLength !== CHUNK_BYTES) {
            throw new RangeError("Invalid R1 Brotli chunk");
        }
        const raw = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
        const blocks = new Uint16Array(CHUNK_BYTES / 2);
        for (let i = 0; i < blocks.length; i++) blocks[i] = raw.getUint16(i * 2, true);
        return blocks;
    } finally {
        stream.free();
    }
};
