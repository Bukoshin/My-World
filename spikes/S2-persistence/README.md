# S2 – Persistenz und Absturzsicherheit
Bearbeiter ChatGPT. Isolierter Wegwerf-Spike, keine Festlegung der Produktionsarchitektur vor S0.
- [x] Offene PRs geprüft: S2 nicht belegt.
- [ ] SQLite WAL Transaktion für Inventar und Voxeländerung implementieren.
- [ ] Idempotente Befehle und Invarianten prüfen.
- [ ] 100 harte Prozessabbrüche mit Wiederöffnung und Integritätsprüfung.
- [ ] Messprotokoll und Review.

D-008 ist Kandidat. Für den Spike liegen Voxel-Deltas zunächst in derselben SQLite-Transaktion wie Inventar und Befehlsjournal. Externe Region-Dateien erst separat mit Crash-Protokoll evaluieren; kein ungesicherter Dual Write. Server und lokaler Host nutzen dieselbe Logik. Kein automatischer Failover. Testdaten künstlich, keine Produktionsspielstände.
