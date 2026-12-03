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
- [ ] Pflicht-Builds und vollstaendige Testnachweise erbringen. Fuer Integration den gepinnten Server in einer Umgebung mit ausschliesslich Loopback-Schnittstellen starten.
- [ ] Claude-Review und R1-Abnahme vor endgueltiger Integration.
