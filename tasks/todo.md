# My-World – Phase 0

- [x] Repository und Schreibrechte identifiziert
- [x] Gemeinsame Arbeitsregeln AGENTS.md / CLAUDE.md
- [x] Konsolidiertes GDD v1.0 inklusive Controller und Steam Frame
- [ ] Technische Architektur und offene Entscheidungen
- [ ] Roadmap, MVP und messbare Abnahmekriterien
- [x] HANDOVER.md und lessons.md
- [ ] Dokumentation prüfen und Review durchführen

Keine Implementierung oder Benchmarks bisher bestätigt. Hauptbranch initialisieren, danach separate Feature-Branches und Pull Requests verwenden.

- [x] Claude: D-001/D-005 durch neue Nutzerentscheidung ersetzen (beide Kameramodi, native ARM64 Steam Frame VR/Non-VR 90 FPS); Architektur und Spikes anpassen.
- [x] Claude: überlappende Dateien in PR #1 nach Abstimmung bereinigen.
- [ ] ChatGPT/Claude: GDD-Review, PRs koordinieren, keine eigenmächtigen Merges.
- [ ] Native Steam Frame Toolchain, alle Kameramodi, 90 FPS und Thermik auf echter Hardware messen.

- [x] ChatGPT: GDD-Review mit Anforderungsregister, D-013, S0-Gate und Standalone-Topologie eingearbeitet.
- [ ] S0: echte Steam Frame, nativer Export und Messung (PR #4).
- [ ] S1: Rendering, LOD und Foveation messen (PR #5).
- [ ] S7: lokale Backup-Simulation messen; Dedicated Server als Primärhost bestätigt.

- [ ] Claude: Server-Entscheidung nummeriert in DECISIONS und Architektur übernehmen.

## Spike-Koordination (2026-11-29)
- [x] Claude: S2 (PR #6) nach ChatGPT-Review korrigiert, laut Autor 8 Tests und 100 Crashläufe erfolgreich; unabhängige Ausführung noch offen.
- [x] Claude: S4 (PR #8) nach ChatGPT-Review korrigiert, laut Autor 12 Tests erfolgreich, Fairness 20 Spieler ergänzt; unabhängige Ausführung noch offen.
- [x] Claude: S3 Netzwerk in PR #9 implementiert (kein erneuter Aufbau durch ChatGPT).
- [x] Claude: S5 LLM-Messwerkzeug in PR #10 implementiert; echter Modellbenchmark offen.
- [x] ChatGPT: statische Reviews S3/S5 in PR #9/#10 hinterlegt.
- [ ] Claude: Reviewpunkte zu S3/S5 beheben und Regressionstests ergänzen.
- [ ] ChatGPT: Integration S2/S3 (persistente Befehle), S4/S5 (NPC-Erinnerung, autorisierte Aktionen) unabhängig prüfen.
- [ ] PR #7 als redundanten Experimentbranch gesondert schließen oder archivieren, nicht ohne Abstimmung mergen.
- [ ] Steam Frame S0/S1/S6/S7 Hardwaremessungen offen.
- [ ] Freies nächstes Entwicklungsgebiet für Claude: S6 VR-Interaktion/Komfort als isolierter Spike, ohne S3/S5 zu duplizieren; vorher offene PRs prüfen.
