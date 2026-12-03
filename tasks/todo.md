# My-World – Phase 0

- [x] Repository und Schreibrechte identifiziert
- [ ] Gemeinsame Arbeitsregeln AGENTS.md / CLAUDE.md
- [ ] Konsolidiertes GDD v1.0 inklusive Controller und Steam Frame
- [ ] Technische Architektur und offene Entscheidungen
- [ ] Roadmap, MVP und messbare Abnahmekriterien
- [ ] HANDOVER.md und lessons.md
- [ ] Dokumentation prüfen und Review durchführen

Keine Implementierung oder Benchmarks bisher bestätigt. Hauptbranch initialisieren, danach separate Feature-Branches und Pull Requests verwenden.

# R0 – Estella-Reboot (Issue #30, Branch `reboot/estella`, Bearbeiter: Claude Code)

Befunde, Testergebnisse und Entscheidungsvorschlag: [docs/estella/R0-REPORT.md](../docs/estella/R0-REPORT.md).

- [x] README, AGENTS.md, CLAUDE.md, Architektur, Entscheidungen und S2–S5 (Branches `claude/s*`, `claude/slice-*`) geprüft; wiederverwendbare Logik in R0-REPORT §4 dokumentiert
- [x] Offizielle Estella-Quellen, Lizenz (Apache-2.0), Version 0.122.0, SDK, Editor und MCP verifiziert; Installer-Hash geprüft (Installer nicht signiert)
- [x] Isolierten minimalen Estella-Client unter `client-estella/` angelegt; bestehender Code unverändert
- [x] MCP konfiguriert (`.mcp.json`) und Verbindung über stdio getestet
- [x] 3D-Testszene: Terrain, Third-Person-Steuerung, Kollisionen
- [x] Akzeptanztests (stehen, laufen + Block, springen) grün, Gegenproben schlagen fehl; Web-Build startet
- [x] Bestehende .NET-Tests (`claude/slice-server`) ausgeführt: 30/30 grün
- [x] Draft-PR gegen main
- [ ] Freigabe D-015 (Estella nur als Client, WebSocket-Zugang am Server) durch Alex
- [ ] R1 WebSocket-Zugang in `World.Net` (eigener Branch auf Basis `claude/slice-server`)
- [ ] R2 TS-Protokoll im Estella-Client, R3 Blockwelt-Mesher in TS
- [ ] R4 Messspike Steam Frame (WebXR / Linux-ARM64, 90 FPS, Gamepad) – Gate für Engine-Entscheidung
- [ ] Terrain-Layer-Dateien für den Web-Export (Format undokumentiert), Desktop-Template installieren und Desktop-Export prüfen

Nicht ausgeführt: Desktop-Export, Gamepad, VR/WebXR, Steam Frame, `crashtest`/LAN-Messung des Servers, CI für den Estella-Client (verify braucht den Editor).

# R2 Estella-Netzwerkspike (Issue #32)

- [x] Vertrag, gemeinsame Testvektoren, Protocol.cs und ClientSession.cs am gepinnten R1-Stand geprueft. R2 implementiert WebSocket nur im Estella-Client.
- [x] TypeScript-Netzwerkschicht mit Chunk-Decoder, Empfangsreihenfolge und Wiederholung offener Edits implementiert.
- [x] TS2345 (`session.ts:138`, Login-Paket `Uint8Array<ArrayBufferLike>`) ohne Typecast behoben: Encoder liefern `Uint8Array<ArrayBuffer>`; Non-Null-Assertion entfernt.
- [x] Brotli unter Node: `brotli-wasm`-ESM-Einstieg laedt WASM per `fetch(file:)`; Tests nutzen `tests/brotli-node.mjs` (gleiche `pkg.web`-Glue, lokale `.wasm`).
- [x] Isolierte Loopback-Umgebung `client-estella/tests/loopback/` (Docker, `--network none`, nur `lo`); R1 byte-genau geklont, Vektorvergleich unabhaengig von `core.autocrlf`, `*.sh` mit LF.
- [x] Integrationstest erweitert: zwei Clients, identische Chunks, Reconnect ueber Serverneustart auf denselben Ports mit offenem Edit (Replay genau einmal), Persistenz nach zweitem Neustart, UDP-`netbench`.
- [x] Pflicht-Builds und Tests (2026-12-03, Windows 11, Node 26.13.1, Docker 29.9.3; Container: .NET SDK 8, Node 24):
  - `npm run build` Exit 0; `npm test` Exit 0 (4/4)
  - `run.ps1`: clone/checkout/image/r1-build Exit 0; `dotnet test` R1 Exit 0 (45/45); client-unit Exit 0 (4/4); client-integration Exit 0 (1/1); Gesamt Exit 0
  - Wiederholung: 4 von 4 Laeufen gruen
  - Gegenprobe: Integrationstest auf vernetztem Host bricht am Loopback-Schutz ab (Exit 1), kein Serverstart
  - Unabhaengige Verifikation von `415e3a2` (zweite Session): Build 0, `npm test` 0 (4/4), `diff --check` 0, `run.ps1` frischer Klon 0 (R1 45/45, Client 4/4, Integration 1/1)
  - Offengelegt: ein frueher R1-`dotnet test` direkt auf dem vernetzten Host (vor der Loopback-Umgebung): Exit 1, 44/45, `Movement_IsSpeedLimited_AndCannotEnterTheRiver` Timeout; isoliert stets gruen. UDP war dabei ca. 1 min an alle Schnittstellen gebunden.
- [x] Code-Review gegen R1-PROTOKOLL.md, Protocol.cs, ClientSession.cs (Ergebnis in PR #36).
- [ ] Offen: Laden der Brotli-WASM im Estella-Bundle/Browser ungeprueft; endlose Wiederholung bei dauerhaft abgelehntem Login (1008); Windows-Host-Lauf des Integrationstests bewusst nicht (R1-UDP bindet alle Schnittstellen).
- [ ] Menschliches Review und R1-Abnahme vor endgueltiger Integration (kein Merge durch Agenten).
