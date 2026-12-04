# R2 – Nachweise aus dem echten Estella-Editor (2026-12-04)

Editor 0.122.0 (vom Menschen gestartet, `allowWrites:true` per `GET /policy` geprueft), angesteuert ueber einen eigenen
MCP-Client im Modus `editor-mcp.mjs --attach`; es wurde kein neuer Editor-Prozess gestartet. R1 lief nur in der
isolierten Bruecke `client-estella/tests/loopback/estella-bridge.ps1` (Docker-Netz `--internal`, Forwarder nur auf
`127.0.0.1:17778`), am Ende mit `-Action stop` entfernt.

| Datei | Inhalt |
| --- | --- |
| `editor-play-r1status.png` | Editor im Play, `R1Network` gewaehlt: `R1Status` ready, Welcomes 1, Chunks 98, 1.581.863 feste Bloecke |
| `editor-play-game.png` | Spielansicht waehrend der Verbindung (R0-Szene; Bloecke rendert erst R3) |
| `editor-play-r1status.log` | MCP-Aufrufe (`set_field`, `set_play`, `step`, `inspect_entity`) und `[R2]`-Logzeilen |
| `r0-verify.log` | R0-Akzeptanz `stand`, `walk-block`, `jump` im Editor: je 6/6 |
| `web-export-edge.png` | `export_game web` in headless Edge 158 (GPU), Seite von `http://127.0.0.1:<port>/` |
| `web-export-console.log` | Konsole und WebSocket-Ereignisse des Exports: Welcome 1 (Spieler 2), `ready`, Brotli-Chunks |
| `web-export-console-player1-refused.log` | Gleicher Export als Spieler 1: `1008 login refused` (Id durch verwaiste Editor-Realm belegt) -> `failed`, keine Wiederholung |
| `fix-session-lifecycle.log` | Nach dem Fix (`link.ts` als Plugin mit `cleanup()`): Sessions schliessen bei Stop und am Ende von `verify` und kommen nicht wieder; nur die alte Realm (vorheriges Bundle) verbindet sich erneut |
| `bridge-forward.log` | Forwarder: jede Verbindung mit Origin (`estella://project`, `http://127.0.0.1:<port>`, Probe `https://evil.example` -> 403) |
| `bridge-r1-head.log` | R1-Start (`--ws-origin=estella://project`) und letzte Tick-Zeilen |

Fuer den Export war `R1Link.enabled` kurz gespeichert (Spieler 2, Name `EstellaWeb`); die Szene wurde danach
auf den versionierten Stand zurueckgesetzt (`enabled:false`, Spieler 1). Die Projekt-Einstellung „Allowed server
origins“ (`packaging.platforms.web.connect`) erlaubt `ws://127.0.0.1:17778`; ohne sie blockiert die CSP des Exports
die Verbindung.
