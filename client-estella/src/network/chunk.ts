import type { BrotliWasmType } from "brotli-wasm";
import { CHUNK_BYTES } from "./protocol.js";

export type ChunkDecoder = (compressed: Uint8Array) => Promise<Uint16Array>;
export type BrotliLoader = () => Promise<BrotliWasmType>;

// Estella/browser: the package's ESM entry initialises the WASM via fetch. Node cannot fetch file: URLs,
// so tests pass a loader that initialises the same pkg.web glue from the local .wasm bytes.
const loadBrotli: BrotliLoader = async () => (await import("brotli-wasm")).default;

export function createChunkDecoder(load: BrotliLoader = loadBrotli): ChunkDecoder {
    let loaded: Promise<BrotliWasmType> | undefined;
    return async (compressed) => {
        loaded ??= load();
        const brotli = await loaded.catch(error => {
            loaded = undefined;
            throw error;
        });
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
}

export const decodeChunk: ChunkDecoder = createChunkDecoder();
