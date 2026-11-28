# Gemeinsame Entwicklungsregeln
Gilt für alle Agenten und Menschen im Projekt My-World (Arbeitstitel Unwritten Realms).

## Ablauf
1. Aktuellen Branch, Git-Status, offene PRs, tasks/todo.md und docs/HANDOVER.md, docs/DECISIONS.md und tasks/lessons.md prüfen, soweit vorhanden.
2. Für nichttriviale Aufgaben Plan mit Checkboxen in tasks/todo.md erstellen und vor Umsetzung kurz mitteilen; Rückfrage nur bei echten Weichenstellungen. Aufgabe und betroffene Module koordinieren.
3. Aufgabe mit Bearbeiter markieren, offene PRs auf Überschneidungen prüfen. Neue Branches mit chatgpt/ oder claude/ beginnen; keine parallelen Änderungen an denselben Dateien ohne Abstimmung. Keine fremden Änderungen zurücksetzen.
4. Kleinste saubere Lösung implementieren; Ursachen beheben statt Workarounds. Keine unnötigen Abhängigkeiten.
5. Tests, Logs, reproduzierbare Benchmarks und Diff prüfen. Nicht ausgeführte Tests ausdrücklich kennzeichnen.
6. Aufgabenstatus, Entscheidungen und Übergabe aktualisieren; nach Korrekturen Ursache und Gegenregel in tasks/lessons.md festhalten.
7. PR mit Umfang, Testnachweisen, Risiken und offenen Punkten erstellen. Kein eigenmächtiges Merge, Force-Push oder Löschen.

## Produktregeln
Klassenloses Fantasy-RPG und autonome Weltsimulation; freie Lebenswege, veränderbare Voxelwelt, Minecraft-artiges Bauen, Valheim-inspirierte Statik, dynamische NPCs und Wirtschaft, 1–20 Spieler, vollständige Gamepad-Bedienung und Steam Frame VR. Keine Kernanforderung stillschweigend entfernen. Zielgrößen und Technologie-Kandidaten sind keine gemessenen Garantien.
Server validiert sämtliche spielrelevanten Aktionen. LLM-Ausgaben sind Vorschläge, keine autoritativen Zustandsänderungen. Eingabegeräte nutzen gemeinsame Aktionen. Offline-Spiel und KI-Fallback berücksichtigen.
Keine Zugangsdaten, privaten Schlüssel oder unlizenzierte Assets committen.

Dokumentation und Kommunikation Deutsch, Code/Bezeichner/Commit-Betreff Englisch. Entscheidungen nummeriert dokumentieren und durch neue Einträge ersetzen, nicht überschreiben. GDD 1.0 enthält aktuelle Nutzerentscheidungen; beide Kameramodi und native Steam Frame 90 FPS mit/ohne VR sind verbindlich.
