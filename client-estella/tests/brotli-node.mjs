import { readFile } from "node:fs/promises";
import { createChunkDecoder } from "../dist/src/network/chunk.js";

// Node cannot fetch file: URLs, which brotli-wasm's ESM entry (index.web.js) does on import.
// Initialise the same pkg.web glue that Estella/browsers load, from the local .wasm bytes.
const pkg = new URL("../node_modules/brotli-wasm/pkg.web/", import.meta.url);

export async function loadBrotliForNode() {
    const brotli = await import(new URL("brotli_wasm.js", pkg).href);
    await brotli.default(await readFile(new URL("brotli_wasm_bg.wasm", pkg)));
    return brotli;
}

export const decodeChunk = createChunkDecoder(loadBrotliForNode);
