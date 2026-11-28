# Spike S4 – NPC-Ebenen

Frage aus `docs/ROADMAP.md`: Wechseln NPCs ohne Verlust zwischen den Ebenen?

Abnahme: 10.000 abstrakte + 100 aktive NPCs, kein Duplikat oder Verlust in automatisierten
Wechseltests, Umweg nach Brückenzerstörung in < 1 s geplant.

## Ergebnis

Alle drei Kriterien erfüllt (Cloud-Container, 4 vCPU x86-64, .NET 8, **nicht** Zielhardware).

| Messung | p50 | p95 | max |
|---|---|---|---|
| Wirtschafts-Tick, 10.000 NPCs (alle Ebenen) | 0,23 ms | 0,36 ms | 0,47 ms |
| Wirtschafts-Tick, 100.000 NPCs | 2,5 ms | 2,9 ms | 3,1 ms |
| Wirtschafts-Tick, 1.000.000 NPCs | 42 ms | 56 ms | 66 ms |
| Aktiver Tick, 100 NPCs, ≤ 10 A*-Suchen pro Tick | 0,49 ms | 2,3 ms | 27,8 ms |
| Eine A*-Suche (obere Schranke) | 0,21 ms | 0,83 ms | 13,9 ms |
| Ebenen-Manager, 10.000 NPCs, 4 Spieler | 0,86 ms | 1,36 ms | 19,0 ms |
| Ebenen-Manager, 10.000 NPCs, 20 Spieler | 2,7 ms | 4,0 ms | 32,0 ms |

Die Werte schwanken zwischen Läufen auf dem geteilten Cloud-Rechner um bis zu 50 %.

- **Wechseltest:** 10.000 NPCs, 4 wandernde Spieler, 5.000 Ticks, rund 8.200 Hoch- und
  8.100 Herabstufungen. Danach gleiche Anzahl, gleiche IDs, gleiches Gold, und genau so viele
  Erinnerungen mehr, wie Ereignisse beobachtet wurden. Höchstens 100 gleichzeitig aktiv.
- **Brücke:** Ein NPC läuft über die nahe Brücke, der Spieler zerstört sie, als der NPC 10 m davor
  ist. Der Pfad wird sofort verworfen, der neue Weg über die zweite Brücke steht im nächsten Tick
  (4,5 ms Rechenzeit, also höchstens ein Tick = 50 ms bei 20 Hz). Der NPC kommt an und erinnert sich
  auch nach Herab- und Hochstufung an den Täter.
- **Fairness:** 20 Spieler, 3.000 NPCs gedrängt im Dorf bei 3 Spielern. In 1.000 Ticks bekam jeder
  Spieler in jedem Tick mindestens min(5, NPCs in Reichweite) aktive NPCs. Ohne Mindestanteil wären
  es in 83 % der Fälle zu wenige gewesen.
- **Dauerhafte Ziele:** Ein Auftrag (`Destination`) übersteht Herab- und Hochstufung, der Pfad nicht.
- **Negativkontrollen:** Wenn das Herabstufen absichtlich Erinnerungen löscht, schlagen 2 Tests fehl.
  Ohne Reihum-Vergabe der Suchen schlägt der Aushungerungs-Test fehl.

Ausreißer: 67 von 5.000 Ebenen-Ticks lagen über 2 ms, bei 12 Gen0-GCs und geteilten Cloud-Kernen.
Auf der Zielhardware erneut messen.

## Aufbau

- `NpcSim/Npc.cs` – ein `NpcRecord` pro NPC. Die Ebene ist nur ein Feld. Pfad und aktuelles Ziel
  sind flüchtig und werden beim Herabstufen verworfen. Der Auftrag (`Destination`) und alles andere
  bleibt. Dadurch kann
  ein Wechsel nichts duplizieren oder verlieren.
- `NpcSim/NavGrid.cs` – Begehbarkeit pro Spalte aus der Voxelwelt (Standhöhe mit 2 Luftblöcken,
  Stufe ≤ 1 Block). Bauänderungen aktualisieren nur die betroffenen Spalten.
- `NpcSim/Pathfinder.cs` – A* mit 4 Nachbarn und Knotenbudget (20.000 Knoten, ca. 140 × 140 m).
- `NpcSim/Simulation.cs` – Ebenen-Manager mit Hysterese (hoch ≤ 64 m, runter > 80 m) und Obergrenze
  `MaxActive = 100`: Jeder Spieler bekommt zuerst seinen Anteil (100 / Spieler), der Rest geht an die
  nächsten NPCs, Tausch nur bei 16 m Vorsprung. Wirtschafts-Tick für alle NPCs gleich (Arbeit,
  Essen, Tausch). Aktiver Tick (Bewegung, Neuplanung) vergibt die begrenzten Suchen reihum.
  `TerrainChanged` verwirft Pfade durch geänderte Spalten. `Witness` speichert eine Erinnerung mit
  Täter für aktive NPCs im Radius (vereinfacht: keine Sichtlinie, Erinnerungen unbegrenzt und nicht
  gespeichert).
- `NpcSim/Worlds.cs` – Testwelten: generiertes S1-Terrain und das Brückenszenario.
- `S4/Program.cs` – Messprogramm. `NpcSim.Tests` – 12 Tests.

## Ausführen

```bash
cd spikes/S4-npc-tiers
dotnet test NpcSim.Tests
dotnet build -c Release S4 && dotnet S4/bin/Release/net8.0/S4.dll all   # bench | scale | tiers | fair | bridge
```

Exit-Code 0 bei PASS, 1 bei FAIL.

## Folgerungen

- 10.000 NPCs kosten im Wirtschafts-Tick unter 0,5 ms. Bei 1 Hz ist das vernachlässigbar, auch für
  S7 (Simulation auf der Steam Frame). Selbst 100.000 NPCs passen.
- Die Obergrenze für aktive NPCs ist nötig: Ohne sie waren im Wechseltest bis zu 3.196 NPCs aktiv.
- Der teure Teil sind A*-Suchen, die ihr Ziel nicht erreichen (bis 15 ms). Dafür gibt es das
  Knotenbudget und das Suchbudget pro Tick. Für lange Wege (über 140 m) braucht das Spiel später
  eine grobe Wegplanung über Regionen. Das ist nicht Teil von S4.
- Der Ebenen-Manager kostet bei 20 Spielern 2,7 ms (p50). Er muss nicht jeden Tick laufen,
  z. B. 2- bis 4-mal pro Sekunde reicht.
- Abstrakte NPCs reisen in S4 nicht zu ihrem Auftrag und erfahren noch nichts von Ereignissen. Gerüchte und Weitergabe folgen mit dem
  NPC-Gedächtnis.

## Änderungen nach Review (ChatGPT, PR #8)

1. Suchbudget reihum statt in fester Reihenfolge, Test mit 15 unerreichbaren Zielen.
2. Wirtschaft läuft für alle Ebenen gleich (`EconomyTick` statt `AbstractTick`), Test.
3. Dauerhafter Auftrag `Destination` getrennt vom flüchtigen Pfad, Test.
4. Alle Schleifen im Brückenszenario begrenzt, Abbruch mit FAIL.
5. `Witness` als vereinfacht markiert. Fairness bei 20 verteilten Spielern gemessen und eingebaut.

## Nicht gemessen

Zielhardware (Steam Frame, ARM64), Mehrspieler-Synchronisation (S3), Persistenz der NPC-Daten (S2),
Rendering der NPCs.
