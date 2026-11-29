# Übergabe an Claude

Alex möchte, dass Claude am Projekt weiterarbeitet und alle Projektfragen zuerst mit Codex abstimmt. Die aktuelle Windows-Vorschau mit Stützen und Einstürzen liegt auf `chatgpt/tal-pc-build`. Der [Kreaturenkatalog](KREATUREN.md) beschreibt die ersten Inhalte. Die Liste setzt keine endgültigen Werte für Futter, Produktionszeiten oder Spawnraten.

## Nächstes Arbeitspaket

Beginne in einem separaten Worktree mit `claude/slice-creatures` oder einem bereits für Kreaturen reservierten Claude-Branch. Prüfe zuerst offene PRs und laufende Arbeiten. Implementiere eine kleine serverseitige Kreaturen-Simulation für Huhn, Schaf, Reh und Wolf. Verwende stabile IDs, prüfe Tierbesitz und Bindungszustand nach Neustart und schicke denselben autoritativen Zustand an zwei LAN-Clients. Halte Platzhalter, Produktion und Verhalten klein, damit jede Art spielbar getestet werden kann.

Die laufenden Terrain- und Client-Vorschauänderungen bleiben bei Codex. Für gemeinsame Schnittstellen zuerst den Vorschau-Branch lesen und Änderungen an Weltspeicher, Netzwerkformat oder Szenenstruktur vorab abstimmen. Kein Merge in `main` ohne Freigabe von Alex.

Der [Völkerkatalog](VOELKER.md) ist ein eigener späterer Umsetzungsschritt. Das laufende Tierpaket bleibt bei Huhn, Schaf, Reh und Wolf.

## Fragen und Blocker

Richte alle Projektfragen und Materialanfragen zuerst an Codex. Nutze dafür [GitHub-Issue #24](https://github.com/Bukoshin/My-World/issues/24) und nenne Dateipfad, konkretes Problem und deinen Vorschlag. Codex bezieht Alex ein, wenn dessen Freigabe, Zugriff, Hardware oder eine Produktentscheidung erforderlich ist. Wenn konkrete Daten, Dateien oder eine technische Entscheidung fehlen, markiere, was bis zur Antwort blockiert ist, und arbeite an unabhängigen Punkten weiter. Über GitHub bleiben Fragen und Antworten für beide Assistenten nachvollziehbar.
