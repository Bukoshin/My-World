# Architektur (Entwurf)

Stand: 2026-11-28. Vorschlag, der durch die Spikes in `docs/ROADMAP.md` bestätigt oder korrigiert wird. Begründungen stehen in `docs/DECISIONS.md`.

## Grundprinzip

Server-authoritativ und multiplayer-first. Auch der Singleplayer startet einen lokalen Server im selben Prozess oder als Kindprozess. Die gesamte Spiellogik liegt in einem engine-freien .NET-Kern. Godot zeichnet nur und nimmt Eingaben an.

```
+-------------------------+         UDP (LiteNetLib)        +-----------------------------+
|  Godot 4.6+ Client (C#) | <-----------------------------> |  Dedicated Server (.NET)    |
|  - Rendering 2,5D / VR  |   Snapshots, Chunk-Deltas,      |  - hostet World.Core        |
|  - Eingabe (Gamepad,    |   Eingabe-Befehle               |  - Tick-Schleife            |
|    Maus, OpenXR)        |                                 |  - Persistenz (SQLite +     |
|  - Meshing für Anzeige  |                                 |    Region-Dateien)          |
+-------------------------+                                 |  - Admin-Web-UI             |
                                                            +--------------+--------------+
                                                                           | HTTP (OpenAI-kompatibel)
                                                                  +--------v--------+
                                                                  | llama.cpp-Server|
                                                                  | (GPU, optional) |
                                                                  +-----------------+
```

## Projektstruktur (geplant)

```
src/
  World.Core/        Reines C#, keine Engine-Abhängigkeit: Voxel, Chunks, Entitäten, Simulation, Regeln
  World.Persistence/ SQLite und Region-Dateien
  World.Net/         Protokoll und LiteNetLib-Anbindung (Server- und Clientseite)
  World.Ai/          LLM-Anbindung, Warteschlange, Validierung, Fallbacks
  World.Server/      Konsolenanwendung, Tick-Schleife, Admin-UI
client/              Godot-Projekt (C#), referenziert World.Core und World.Net
tests/               xUnit-Tests je Projekt, Langzeit- und Invariantentests
spikes/              Wegwerf-Prototypen S1–S6 mit Messprotokollen
data/                Inhaltsdefinitionen (JSON): Blöcke, Items, Rezepte, NPC-Archetypen
```

## Kernbausteine

| Baustein | Ansatz |
|---|---|
| Voxel-Daten | Chunks 32³, Paletten-Kompression, nur Änderungen gegenüber dem Seed werden gespeichert. Generator-Version pro Welt fixiert. |
| Meshing | Greedy Meshing in C#, asynchron. Schnittebene für den Untergrund blendet Ebenen oberhalb einer Höhe aus. |
| Statik | Gitterbasierte Stabilitätsweitergabe pro Bauteil, deterministisch. Keine Starrkörperphysik für Gebäude. |
| NPC-Ebenen | Ebene 1 abstrakt (grobe Ticks, ereignisbasiert), Ebene 2 aktiv (Utility AI + Planer für mehrstufige Aufgaben), Ebene 3 LLM nur für Dialog und seltene große Entscheidungen. Ein NPC ist immer genau ein Datensatz, die Ebene ist nur ein Zustand. |
| Wegfindung | Hierarchisch: lokale Voxel-Navigation im aktiven Bereich, Regionsgraph für Fernwege. Neuberechnung nur betroffener Abschnitte. |
| Wirtschaft | Ledger mit Buchungen statt direkter Wertänderung. Invariantentests gegen Geld- und Itemduplikation. |
| Eingabe | Abstrakte Aktionen, getrennte Belegung für Gamepad, Maus/Tastatur und OpenXR. |
| VR | Eigene Kamera-Szene (XROrigin3D) mit Diorama-Ansicht. Simulation und Netzwerk unverändert. |

## Bewusst später

Flüssigkeiten, große Einstürze im Multiplayer, Kreaturenzucht, Politik, Modding-API, Internet-Multiplayer, eigenständige Steam-Frame-Version.
