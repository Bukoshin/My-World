// R2 browser check (issue #32): bundles the production network code (tests/browser/harness.ts) with Estella's
// own esbuild and the options of Estella 0.122.0's script bundle (esm, browser, es2020), serves it on
// 127.0.0.1 like a web export (no .wasm beside scripts.mjs unless withWasm=1), opens it in headless Edge and
// prints what the page reports after connecting to R1 through tests/loopback/estella-bridge.ps1.
//
// usage: node tests/browser/run.mjs <clientDir> <estellaEsbuildDir> <outDir> <withWasm:0|1>
//   estellaEsbuildDir: %LOCALAPPDATA%/Programs/estella-editor/resources/app.asar.unpacked/node_modules/esbuild
import { createServer } from "node:http";
import { mkdirSync, readFileSync, writeFileSync, copyFileSync, rmSync, mkdtempSync } from "node:fs";
import { join } from "node:path";
import { tmpdir } from "node:os";
import { spawn } from "node:child_process";
import { createRequire } from "node:module";
const [client, esbuildDir, out, withWasm] = process.argv.slice(2);
const esbuild = createRequire(join(esbuildDir, "package.json"))(esbuildDir);
rmSync(out, { recursive: true, force: true }); mkdirSync(out, { recursive: true });
const src = readFileSync(new URL("./harness.ts", import.meta.url), "utf8").replaceAll("CLIENT", client.replaceAll("\\", "/"));
writeFileSync(join(out, "entry.ts"), src);
// Same options as Estella 0.122.0 web export / play script bundle (format esm, platform browser, target es2020).
const r = await esbuild.build({ entryPoints: [join(out, "entry.ts")], bundle: true, format: "esm", platform: "browser",
    target: "es2020", outfile: join(out, "scripts.mjs"), write: true, logLevel: "silent", metafile: true });
console.log("esbuild", esbuild.version, "warnings", r.warnings.length, "inputs", Object.keys(r.metafile.inputs).filter(k => /brotli|network/.test(k)).join(", "));
const glue = readFileSync(join(out, "scripts.mjs"), "utf8");
console.log("bundle contains new URL(... import.meta.url):", /new URL\("brotli_wasm_bg\.wasm", import\.meta\.url\)/.test(glue));
copyFileSync(new URL("./index.html", import.meta.url), join(out, "index.html"));
if (withWasm === "1") copyFileSync(join(client, "node_modules/brotli-wasm/pkg.web/brotli_wasm_bg.wasm"), join(out, "brotli_wasm_bg.wasm"));
const types = { ".html": "text/html", ".mjs": "text/javascript", ".wasm": "application/wasm" };
const requests = [];
const server = createServer((req, res) => {
    requests.push(req.method + " " + req.url);
    if (req.url === "/result") {
        let body = ""; req.on("data", c => body += c); req.on("end", () => {
            res.end("ok"); console.log("RESULT", body); console.log("requests", requests.join(" | ")); finish(0);
        }); return;
    }
    const file = join(out, req.url === "/" ? "index.html" : req.url.slice(1));
    try { const data = readFileSync(file); res.writeHead(200, { "content-type": types[file.slice(file.lastIndexOf("."))] ?? "application/octet-stream" }); res.end(data); }
    catch { res.writeHead(404); res.end(); }
}).listen(0, "127.0.0.1", () => {
    const url = `http://127.0.0.1:${server.address().port}/`;
    const profile = mkdtempSync(join(tmpdir(), "r2-edge-"));
    console.log("serving", url);
    browser = spawn("C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe", ["--headless=new", "--disable-gpu",
        "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-background-networking",
        "--disable-component-update", "--disable-extensions", "--user-data-dir=" + profile, url], { stdio: "ignore" });
});
let browser;
const finish = code => { browser?.kill(); server.close(); setTimeout(() => process.exit(code), 300); };
setTimeout(() => { console.log("TIMEOUT; requests", requests.join(" | ")); finish(1); }, 40000);
