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
- [x] Godot-Client: 2,5D-Kamera, Gamepad, Meshing aus S1, Blöcke abbauen/setzen, NPCs interpoliert (Sichtprüfung am PC offen)
- [x] LLM-Dialog: S5 an die Ereignis-IDs anbinden, begrenzte Warteschlange, Prüfungen I06–I10 (`src/README.md`, Messung auf RTX 2070 offen)
- [x] VR-Diorama: Tischmodell mit Greifen, Zoomen, Strahl, Bauen per Controller; Rauchtest ohne Headset (`client/README.md`, Messung auf der Steam Frame offen)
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

## Review Godot-Client

Kompiliert gegen Godot.NET.Sdk 4.7.2. Rauchtest mit echtem Godot 4.7.2 headless gegen den Server und im lokalen Host bestanden (98 Chunks gemesht, Edit bestätigt). Offen: Sichtprüfung, Spielgefühl und FPS am PC, Gamepad-Hardware, Steam Frame.

## Review LLM-Dialog

53 Tests grün, Dialog- und Netzwerk-Tests 3× wiederholt ohne Fehler, Godot-Client baut. Die Warteschlange bleibt bei 20 gleichzeitigen Fragen und hängendem Modell begrenzt, der Server-Tick läuft weiter. Offen: echte Latenz mit Modell auf der RTX 2070 (`llmbench`), TTS, Tierwechsel.

## Review VR-Diorama

Headless-Rauchtest mit simulierten Händen besteht wiederholt (Greifen, Drehen, Skalieren, Strahl trifft den Zielblock, Abbau bestätigt), der 2,5D-Rauchtest unverändert, `--xr` ohne OpenXR fällt sauber auf 2,5D zurück. Beide Rauchtests jetzt in der CI. Offen: echtes Headset, 90 FPS auf der Steam Frame, Tischrand-Clipping, Komfort.
