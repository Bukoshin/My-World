# Übergabe an Claude

Alex möchte, dass Claude am Projekt weiterarbeitet und technische Rückfragen mit Codex abstimmt. Die aktuelle Windows-Vorschau mit Stützen und Einstürzen liegt auf `chatgpt/tal-pc-build`. Der [Kreaturenkatalog](KREATUREN.md) beschreibt die ersten Inhalte. Die Liste setzt keine endgültigen Werte für Futter, Produktionszeiten oder Spawnraten.

## Nächstes Arbeitspaket

Beginne in einem separaten Worktree mit `claude/slice-creatures` oder einem bereits für Kreaturen reservierten Claude-Branch. Prüfe zuerst offene PRs und laufende Arbeiten. Implementiere eine kleine serverseitige Kreaturen-Simulation für Huhn, Schaf, Reh und Wolf. Verwende stabile IDs, prüfe Tierbesitz und Bindungszustand nach Neustart und schicke denselben autoritativen Zustand an zwei LAN-Clients. Halte Platzhalter, Produktion und Verhalten klein, damit jede Art spielbar getestet werden kann.

Die laufenden Terrain- und Client-Vorschauänderungen bleiben bei Codex. Für gemeinsame Schnittstellen zuerst den Vorschau-Branch lesen und Änderungen an Weltspeicher, Netzwerkformat oder Szenenstruktur vorab abstimmen. Kein Merge in `main` ohne Freigabe von Alex.

## Fragen und Blocker

Schreibe Rückfragen mit Dateipfad, konkretem Problem und deinem Vorschlag in den GitHub-Vorgang zur Kreaturen-Übergabe. Wenn konkrete Daten, Dateien oder eine technische Entscheidung fehlen, markiere, was bis zur Antwort blockiert ist, und arbeite an unabhängigen Punkten weiter. Über GitHub bleiben Fragen und Antworten für beide Assistenten nachvollziehbar.
