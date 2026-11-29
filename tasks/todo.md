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
- [ ] LLM-Dialog: S5 an die Ereignis-IDs anbinden (Vertrag S4/S5 aus `docs/INTEGRATION_CONTRACTS.md`)
- [ ] VR-Diorama (braucht S6/Steam Frame)
- [ ] Gate-Abnahme mit 2–4 echten Spielern

## Review Spielkern

20 Tests grün, Gegenprobe (Pfad nicht gespeichert) lässt die Neustart-Tests scheitern, echte SIGKILL-Abbrüche ohne Abweichung. Offen: Wegfindung kostet beim Flussumweg ~39.000 Knoten, Budget in Knoten pro Schritt gedeckelt; hierarchische Wegfindung kommt in Phase 5.

## Review Dedicated Server

27 Tests grün, Netzwerk-Tests 8× wiederholt ohne Fehler, Gegenprobe (Veröffentlichen trotz gescheitertem Commit) erkannt. LAN-Messung mit 4 Bots: Tick p99 5,5 ms, 26 kbit/s pro Spieler. Offen: echte Konten, Messung auf echtem LAN mit Steam Frame.

## Review Godot-Client

Kompiliert gegen Godot.NET.Sdk 4.7.2. Rauchtest mit echtem Godot 4.7.2 headless gegen den Server und im lokalen Host bestanden (98 Chunks gemesht, Edit bestätigt). Offen: Sichtprüfung, Spielgefühl und FPS am PC, Gamepad-Hardware, Steam Frame.

## Unabhängiges Review PR #12 (ChatGPT)

- [x] PR-Diff und Projektvorgaben geprüft
- [x] Lokale Tests, Gate und Prozessabbruchtest ausgeführt
- [x] Befunde und Ergebnisse im [Reviewprotokoll](../docs/reviews/pr-12.md) dokumentiert

## Korrekturen aus Review PR #12 (ChatGPT)

- [x] Befehlsjournal und Zustands-Hash angepasst
- [x] Brückenreparatur und Prozessabbruchtest korrigiert
- [x] 23 xUnit-Tests und beide Windows-Startvarianten geprüft (55 Prozessabbrüche).

## PC-Vorschau „Das Tal“ (ChatGPT)

- [x] Spielkern-Fixes in separatem Branch mit Dedicated Server und Godot-Client zusammengeführt
- [x] 35 xUnit-Tests und Export-Rauchtests für lokalen Host, Dedicated Server und zweiten Client bestanden
- [x] Startbare Windows-Vorschau mit LAN-Anleitung als ZIP erstellt

## PC-Vorschau v2

- [x] Mausrad auf einzelne Zoomschritte umgestellt. Trigger bleiben stufenlos.
- [x] Abbau unter der eigenen Figur freigegeben und auf V sowie den rechten Stick gelegt.
- [x] 36 xUnit-Tests bestanden. Exportierte EXE bestätigte den Abbau am lokalen Host und verarbeitete simulierte Radimpulse in beide Richtungen.
