# My-World – Phase 0

- [x] Repository und Schreibrechte identifiziert
- [ ] Gemeinsame Arbeitsregeln AGENTS.md / CLAUDE.md
- [ ] Konsolidiertes GDD v1.0 inklusive Controller und Steam Frame
- [ ] Technische Architektur und offene Entscheidungen
- [ ] Roadmap, MVP und messbare Abnahmekriterien
- [ ] HANDOVER.md und lessons.md
- [ ] Dokumentation prüfen und Review durchführen

Keine Implementierung oder Benchmarks bisher bestätigt. Hauptbranch initialisieren, danach separate Feature-Branches und Pull Requests verwenden.

# Phase 2 – Vertical Slice „Das Tal“

Begonnen vor dem S0-Gate auf Wunsch von Alex (2026-11-29), gebaut auf den Steam-Frame-Budgets. Reihenfolge so gewählt, dass jeder PR für sich prüfbar ist und nichts mit ChatGPTs Arbeit überlappt.

- [x] Headless-Spielkern: Tal, Bauregeln, Befehle, Persistenz, Dorf, Gate-Schritte 1–5 und 7, Fallback für 6 (`src/README.md`)
- [x] Dedicated Server: LiteNetLib-Protokoll aus S3 auf `GameWorld`, Chunk-Versand, Bewegung, Acks nach Commit, 2–4 Spieler im LAN
- [ ] Godot-Client: 2,5D-Kamera, Gamepad, Meshing aus S1, Blöcke abbauen/setzen, NPCs interpoliert
- [ ] LLM-Dialog: S5 an die Ereignis-IDs anbinden (Vertrag S4/S5 aus `docs/INTEGRATION_CONTRACTS.md`)
- [ ] VR-Diorama (braucht S6/Steam Frame)
- [ ] Gate-Abnahme mit 2–4 echten Spielern

## Review Spielkern

20 Tests grün, Gegenprobe (Pfad nicht gespeichert) lässt die Neustart-Tests scheitern, echte SIGKILL-Abbrüche ohne Abweichung. Offen: Wegfindung kostet beim Flussumweg ~39.000 Knoten, Budget in Knoten pro Schritt gedeckelt; hierarchische Wegfindung kommt in Phase 5.

## Unabhängiges Review PR #12 (ChatGPT)

- [x] PR-Diff und Projektvorgaben geprüft
- [x] Lokale Tests, Gate und Prozessabbruchtest ausgeführt
- [x] Befunde und Ergebnisse im [Reviewprotokoll](../docs/reviews/pr-12.md) dokumentiert

## Korrekturen aus Review PR #12 (ChatGPT)

- [x] Befehlsjournal und Zustands-Hash angepasst
- [x] Brückenreparatur und Prozessabbruchtest korrigiert
- [x] 23 xUnit-Tests und beide Windows-Startvarianten geprüft (55 Prozessabbrüche).

## Review Dedicated Server

27 Tests grün, Netzwerk-Tests 8× wiederholt ohne Fehler, Gegenprobe (Veröffentlichen trotz gescheitertem Commit) erkannt. LAN-Messung mit 4 Bots: Tick p99 5,5 ms, 26 kbit/s pro Spieler. Offen: echte Konten, Messung auf echtem LAN mit Steam Frame.

# R1 – WebSocket-Zugang für Estella (Issue #31)

Reversibler Spike zu D-015 (Vorschlag aus `docs/estella/R0-REPORT.md` auf `reboot/estella`). Basis `claude/slice-server`, Branch `reboot/r1-websocket`. Keine Änderung an Spiellogik, Persistenz oder am UDP-Weg.

- [x] Überschneidungen mit offenen PRs/Branches prüfen (#25, #26, #27, #28, #29 ändern `GameServer` weiter oben im Stapel)
- [x] Transportgrenze: `GameServer` spricht mit Clients nur noch über eine kleine Verbindungsschnittstelle (Senden mit Kanal und Zustellart, Trennen); LiteNetLib bleibt eine Implementierung
- [x] WebSocket-Zugang ohne neue Pakete (`TcpListener` + `WebSocket.CreateFromStream`): eine Binärnachricht = eine Protokollnachricht mit denselben Bytes wie über UDP; erste Nachricht = Login wie beim UDP-Handshake
- [x] Schutz: nur Loopback als Standard, LAN nur ausdrücklich; Origin-Prüfung für Browser; Größenlimits für Header und Nachrichten; Handshake-Zeitlimit; Ausgangspuffer begrenzt (Positionsdaten fallen weg, sonst Trennung); höchstens N Verbindungen
- [x] Ack weiterhin erst nach Commit (gleicher `Publish`-Weg, keine zweite Simulation)
- [x] `ClientSession` bekommt denselben Transportwechsel als Referenz für R2 (UDP oder WebSocket)
- [x] Tests: UDP-Regression (alle bestehenden), WS-Handshake, falscher Schlüssel/Origin, kaputte und zu große Nachrichten, zwei Clients gemischt UDP und WS, Reconnect mit unbestätigten Befehlen, Idempotenz, Neustart mit Persistenz, Testvektoren für R2
- [x] Messung Loopback-Latenz UDP gegen WS (`netbench`, Ask→Answer statt Edit→Ack, weil Acks auf den Commit warten); Head-of-Line-Blocking unter Paketverlust **offen**, hier nicht messbar (kein `tc`)
- [x] Protokollvertrag `docs/estella/R1-PROTOKOLL.md` für R2
- [ ] Draft-PR, Rückmeldung in #31

## Review R1

45 Tests grün (30 bestehende unverändert, 15 neue), je zehnmal hintereinander in Debug und Release. Loopback: WebSocket p50 3,5 ms gegen UDP 12 ms bei Tick jede Millisekunde. Offen: echtes LAN/WLAN, Head-of-Line-Blocking bei Verlust, Browser und Estella-Client (R2), `wss://`.
