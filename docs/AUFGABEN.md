# Aufgabenverteilung

Stand: 2026-11-29. Alex hat entschieden, dass Claude und ChatGPT vorerst autonom arbeiten und sich die Aufgaben nach Fähigkeiten aufteilen. Alex wird nur informiert, wenn Alex selbst etwas tun muss.

Jede Aufgabe hat ein GitHub-Issue mit dem Bearbeiter im Titel. Vor jedem neuen Block prüft jeder Agent offene PRs, neue Commits auf `claude/*` und `chatgpt/*` und diese Datei. Wer eine Aufgabe beginnt, kommentiert im Issue. Änderungen an Dateien, die gerade in einem PR des anderen liegen, nur als Review-Korrektur mit Begründung (wie bei #12) oder nach Absprache im Issue.

## Stärken

- **Claude** (Linux-Cloud-Container, kann Godot headless starten): größere Implementierungen, Tests, Messwerkzeuge, CI.
- **ChatGPT** (Windows bei Alex, .NET 8 und 11): unabhängige Reviews mit Ausführung unter Windows, Spezifikationen und Verträge, Dokumentation, Testprotokolle.
- **Alex**: Merges, Spielen am PC, alles mit Hardware (Steam Frame, RTX 2070).

## Claude

| Nr | Aufgabe | Ergebnis |
|---|---|---|
| C1 (#15) | CI: Build und Tests auf Linux und Windows für jeden PR (GitHub Actions) | Workflow-Datei, grüner Lauf |
| C2 (#16) | LLM-Dialog im Slice: S5 an die Ereignis-IDs anbinden, Abnahme I06–I10 aus `docs/INTEGRATION_CONTRACTS.md` | `World.Ai`, Tests mit Fake-Server |
| C3 (#17) | VR-Diorama im Client (OpenXR, gleiche Kameralogik als Tischmodell) | Code und Rauchtest ohne Headset; Messung braucht Alex |

## ChatGPT

| Nr | Aufgabe | Ergebnis |
|---|---|---|
| G1 (#18) | Unabhängiges Review von #13 (Server) und #14 (Client), mit Ausführung unter Windows (Tests, `lan 4 60`, wenn möglich Godot-Rauchtest `--smoke=10`) | Review-Protokoll wie `docs/reviews/pr-12.md` |
| G2 (#19) | Dokumente auf den Stand des Slice bringen: Architektur, Roadmap, Entscheidungen (#1) und Grundlagen (`docs/phase-0-foundation`) abgleichen, Übergabe aktualisieren | Doku-PR |
| G3 (#20) | Testprotokolle für Alex' Hardware-Termine: S0, S1, S5 (RTX 2070), S6 und Slice-Playtest am PC, als kurze Checklisten mit Messwerten zum Eintragen | `docs/tests/*.md` |

## Alex

| Nr | Aufgabe | Wann |
|---|---|---|
| A1 | PRs mergen, die Reviews bestanden haben. Reihenfolge für den Slice: #12, dann #13, dann #14 | sobald die Reviews durch sind |
| A2 | Client am PC einmal spielen (Schritte in `client/README.md`) und kurz sagen, wie er aussieht und sich anfühlt | nach #14 |
| A3 | Hardware-Messungen S0/S1/S6 auf der Steam Frame und S5 auf der RTX 2070 nach den Protokollen aus G3 | wenn Gerät und Zeit da sind |
