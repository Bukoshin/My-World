# Arbeitsregeln für alle KI-Assistenten (Claude, ChatGPT, …)

Dieses Projekt wird von Alex mit mehreren KI-Assistenten entwickelt. Diese Datei ist die gemeinsame Grundlage. `CLAUDE.md` verweist hierher.

## Vor jeder Aufgabe

1. `docs/DECISIONS.md` lesen. Was dort steht, gilt. Abweichungen nur mit neuem Eintrag und Begründung.
2. `tasks/todo.md` lesen und den eigenen Punkt dort markieren.
3. `tasks/lessons.md` lesen, damit bekannte Fehler nicht wiederholt werden.

## Arbeitsweise

- Ab 3 Schritten oder bei Architekturfragen zuerst planen und den Plan in `tasks/todo.md` festhalten.
- Nur bei echten Weichenstellungen nachfragen. Sonst die sinnvollste Annahme treffen und in einem Satz nennen.
- Root Cause vor Workaround. Danach die minimal nötige Änderung, kein Overengineering.
- Bei Problemen stoppen und neu planen, statt um den Fehler herum zu bauen.
- Keine erfundenen Benchmarks, Testergebnisse oder erledigten Arbeiten. Nichts ist fertig ohne Nachweis (Test, Log, Messprotokoll).
- Nach jeder Korrektur durch Alex: Eintrag in `tasks/lessons.md` (Fehler → Gegenregel → was das künftig verhindert).

## Git

- `main` ist geschützt. Jede Änderung über einen eigenen Branch und Pull Request.
- Branch-Präfix nach Assistent: `claude/…`, `chatgpt/…`. So ist sichtbar, wer woran arbeitet.
- Kleine Pull Requests mit einem Thema. Vor dem Start prüfen, ob ein offener PR dasselbe Thema berührt.

## Sprache

- Dokumentation und Kommunikation auf Deutsch.
- Code, Bezeichner und Commit-Betreff auf Englisch.
