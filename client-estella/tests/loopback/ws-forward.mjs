// TCP forwarder for the Estella editor bridge (estella-bridge.ps1). Runs in its own container that sits on
// Docker's default bridge (for the 127.0.0.1-only port publish) and on the internal network (to reach R1).
// It forwards bytes unchanged and logs each connection's HTTP request line and Origin header, so the
// origin the Estella play realm sends is on record. R1 itself has no route out of the internal network.
import { connect, createServer } from "node:net";

const [listenPort, targetHost, targetPort] = process.argv.slice(2);
let next = 0;

createServer(client => {
    const id = ++next;
    const upstream = connect(Number(targetPort), targetHost);
    let head = "";
    const peek = chunk => {
        head += chunk.toString("latin1");
        const end = head.indexOf("\r\n\r\n");
        if (end < 0 && head.length < 8192) return;
        client.off("data", peek);
        const lines = head.slice(0, end < 0 ? head.length : end).split("\r\n");
        const origin = lines.find(line => /^origin:/i.test(line)) ?? "Origin: (none)";
        console.log(`#${id} ${lines[0]} | ${origin}`);
    };
    client.on("data", peek);
    client.pipe(upstream).pipe(client);
    let done = false;
    const close = what => () => {
        if (done) return;
        done = true;
        console.log(`#${id} ${what}`);
        client.destroy();
        upstream.destroy();
    };
    client.on("error", close("client error"));
    upstream.on("error", close("upstream error"));
    client.on("close", close("closed"));
}).listen(Number(listenPort), "0.0.0.0", () => {
    console.log(`forwarding :${listenPort} -> ${targetHost}:${targetPort}`);
});
