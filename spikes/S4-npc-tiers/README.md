# Spike S4 – NPC-Ebenen

Frage aus `docs/ROADMAP.md`: Wechseln NPCs ohne Verlust zwischen den Ebenen?

Abnahme: 10.000 abstrakte + 100 aktive NPCs, kein Duplikat oder Verlust in automatisierten
Wechseltests, Umweg nach Brückenzerstörung in < 1 s geplant.

## Ergebnis

Alle drei Kriterien erfüllt (Cloud-Container, 4 vCPU x86-64, .NET 8, **nicht** Zielhardware).

| Messung | p50 | p95 | max |
|---|---|---|---|
| Abstrakter Tick, 10.000 NPCs | 0,15 ms | 0,18 ms | 0,22 ms |
| Abstrakter Tick, 100.000 NPCs | 1,35 ms | 1,50 ms | 1,53 ms |
| Abstrakter Tick, 1.000.000 NPCs | 33,5 ms | 43,6 ms | 44,7 ms |
| Aktiver Tick, 100 NPCs, ≤ 10 A*-Suchen pro Tick | 0,37 ms | 1,33 ms | 15,3 ms |
| Eine A*-Suche (obere Schranke) | 0,17 ms | 0,49 ms | 15,3 ms |
| Ebenen-Manager, 10.000 NPCs, 4 Spieler | 0,66 ms | 0,86 ms | 9,0 ms |

- **Wechseltest:** 10.000 NPCs, 4 wandernde Spieler, 5.000 Ticks, rund 10.600 Hoch- und
  10.500 Herabstufungen. Danach gleiche Anzahl, gleiche IDs, gleiches Gold, und genau so viele
  Erinnerungen mehr, wie Ereignisse beobachtet wurden. Höchstens 100 gleichzeitig aktiv.
- **Brücke:** Ein NPC läuft über die nahe Brücke, der Spieler zerstört sie, als der NPC 10 m davor
  ist. Der Pfad wird sofort verworfen, der neue Weg über die zweite Brücke steht im nächsten Tick
  (4,5 ms Rechenzeit, also höchstens ein Tick = 50 ms bei 20 Hz). Der NPC kommt an und erinnert sich
  auch nach Herab- und Hochstufung an den Täter.
- **Negativkontrolle:** Wenn das Herabstufen absichtlich Erinnerungen löscht, schlagen 2 der 8 Tests
  fehl. Die Tests erkennen also Verlust.

Ausreißer: 67 von 5.000 Ebenen-Ticks lagen über 2 ms, bei 12 Gen0-GCs und geteilten Cloud-Kernen.
Auf der Zielhardware erneut messen.

## Aufbau

- `NpcSim/Npc.cs` – ein `NpcRecord` pro NPC. Die Ebene ist nur ein Feld. Pfad und Ziel sind
  flüchtig und werden beim Herabstufen verworfen, alles andere bleibt unverändert. Dadurch kann
  ein Wechsel nichts duplizieren oder verlieren.
- `NpcSim/NavGrid.cs` – Begehbarkeit pro Spalte aus der Voxelwelt (Standhöhe mit 2 Luftblöcken,
  Stufe ≤ 1 Block). Bauänderungen aktualisieren nur die betroffenen Spalten.
- `NpcSim/Pathfinder.cs` – A* mit 4 Nachbarn und Knotenbudget (20.000 Knoten, ca. 140 × 140 m).
- `NpcSim/Simulation.cs` – Ebenen-Manager mit Hysterese (hoch ≤ 64 m, runter > 80 m), Obergrenze
  `MaxActive = 100` (die nächsten NPCs gewinnen, Tausch nur bei 16 m Vorsprung), abstrakter Tick
  (Arbeit, Essen, Tausch), aktiver Tick (Bewegung, Neuplanung), `TerrainChanged` (verwirft Pfade
  durch geänderte Spalten), `Witness` (Erinnerung mit Täter für aktive NPCs im Wahrnehmungsradius).
- `NpcSim/Worlds.cs` – Testwelten: generiertes S1-Terrain und das Brückenszenario.
- `S4/Program.cs` – Messprogramm. `NpcSim.Tests` – 8 Tests.

## Ausführen

```bash
cd spikes/S4-npc-tiers
dotnet test NpcSim.Tests
dotnet build -c Release S4 && dotnet S4/bin/Release/net8.0/S4.dll all   # bench | scale | tiers | bridge
```

Exit-Code 0 bei PASS, 1 bei FAIL.

## Folgerungen

- 10.000 abstrakte NPCs kosten unter 0,2 ms pro Tick. Bei 1 Hz ist das vernachlässigbar, auch für
  S7 (Simulation auf der Steam Frame). Selbst 100.000 NPCs passen.
- Die Obergrenze für aktive NPCs ist nötig: Ohne sie waren im Wechseltest bis zu 3.196 NPCs aktiv.
- Der teure Teil sind A*-Suchen, die ihr Ziel nicht erreichen (bis 15 ms). Dafür gibt es das
  Knotenbudget und das Suchbudget pro Tick. Für lange Wege (über 140 m) braucht das Spiel später
  eine grobe Wegplanung über Regionen. Das ist nicht Teil von S4.
- Abstrakte NPCs erfahren in S4 noch nichts von Ereignissen. Gerüchte und Weitergabe folgen mit dem
  NPC-Gedächtnis.

## Nicht gemessen

Zielhardware (Steam Frame, ARM64), Mehrspieler-Synchronisation (S3), Persistenz der NPC-Daten (S2),
Rendering der NPCs.
