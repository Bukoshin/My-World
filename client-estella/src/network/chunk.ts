import type { BrotliWasmType } from "brotli-wasm";
import initBrotli, * as embedded from "./brotli-wasm.generated.js";
import { CHUNK_BYTES } from "./protocol.js";

export type ChunkDecoder = (compressed: Uint8Array) => Promise<Uint16Array>;
export type BrotliLoader = () => Promise<BrotliWasmType>;

/** Brotli could not be loaded at all: retrying the connection cannot fix this, so the session gives up. */
export class BrotliUnavailableError extends Error {
    constructor(cause: unknown) {
        super("Brotli WASM unavailable: " + String(cause));
        this.name = "BrotliUnavailableError";
    }
}

// Default for Estella (play realm, web export), browsers and Node: the .wasm bytes are embedded in the bundle
// (scripts/embed-brotli-wasm.mjs), because Estella's script bundle ships no .wasm next to scripts.mjs and the
// package's own entry would fetch one relative to import.meta.url (a 404 there).
const loadBrotli: BrotliLoader = async () => {
    const bytes = Uint8Array.from(atob(embedded.BROTLI_WASM_BASE64), c => c.charCodeAt(0));
    await initBrotli(bytes);
    const brotli: BrotliWasmType = embedded;
    return brotli;
};

export function createChunkDecoder(load: BrotliLoader = loadBrotli): ChunkDecoder {
    let loaded: Promise<BrotliWasmType> | undefined;
    return async (compressed) => {
        loaded ??= load();
        const brotli = await loaded.catch(error => {
            loaded = undefined;
            throw new BrotliUnavailableError(error);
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
