# Architektur (Entwurf)

Stand: 2026-11-28. Vorschlag, der durch die Spikes in `docs/ROADMAP.md` bestätigt oder korrigiert wird. Begründungen stehen in `docs/DECISIONS.md`.

## Grundprinzip

Server-authoritativ und multiplayer-first. Auch der Singleplayer startet einen lokalen Server im selben Prozess oder als Kindprozess. Die gesamte Spiellogik liegt in einem engine-freien .NET-Kern. Godot zeichnet nur und nimmt Eingaben an.

Zielplattformen (D-012): Windows/Linux x86-64 und Steam Frame nativ ARM64 (mit und ohne VR), jeweils mit 90 FPS auf der Steam Frame als Referenz. Ob der .NET-Kern auf der Steam Frame lauffähig ist, prüft Spike S0. Hosting (D-014): Primär hostet ein Dedicated Server, alle Clients einschließlich Steam Frame verbinden sich dorthin. Der lokale Host auf dem Gerät ist Rückfalloption; wie viel Simulation er auf der Steam Frame trägt, misst Spike S7. Failover und Spielstandtransfer sind offen.

```
+-------------------------+         UDP (LiteNetLib)        +-----------------------------+
|  Godot 4.6+ Client (C#) | <-----------------------------> |  Dedicated Server (.NET)    |
|  - Rendering: 2,5D, Ego,|   Snapshots, Chunk-Deltas,      |  - hostet World.Core        |
|    3rd-Person, VR       |   Eingabe-Befehle               |  - Tick-Schleife            |
|  - Eingabe (Gamepad,    |                                 |                             |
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
| Kameramodi | Ein Kamera-Controller pro Modus (Isometrisch, Third-Person, Ego, VR-Diorama, immersives VR) über gemeinsamen Eingabeaktionen. Simulation und Netzwerk wissen nichts vom Modus. |
| VR | OpenXR (XROrigin3D). Diorama: Welt als Tischmodell. Immersiv: Ego-Ansicht mit Komfort-Lokomotion (Teleport/Snap-Turn). |
| Foveation | VR: OpenXR-Foveation. Ohne VR: VRS-Dichte-Textur am Viewport, Mitte voll, Rand 2×2 bzw. 4×4 (D-013). |
| Performance-Budget | 11,11 ms pro Frame auf der Steam Frame. Inhaltsbudget (Sichtweite, aktive NPCs, Physik) gilt für alle Plattformen, nur Grafikprofile skalieren. |

## Bewusst später

Flüssigkeiten, große Einstürze im Multiplayer, Kreaturenzucht, Politik, Modding-API, Internet-Multiplayer.
