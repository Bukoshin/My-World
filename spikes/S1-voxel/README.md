# Spike S1: Voxel-Pipeline

**Frage:** Tragen C#-Meshing und Godot-Rendering die 2,5D- und die Ego-Ansicht innerhalb des Budgets aus `docs/PERFORMANCE_BUDGET.md`? Wegwerf-Prototyp, getrennt von `client/`.

## Aufbau

| Teil | Inhalt |
|---|---|
| `VoxelCore/` | Engine-frei: Chunks 32³ (1 m Voxel), Terrain-Generator mit Höhlen (FastNoiseLite, MIT, vendored), Greedy Meshing mit Nachbar-Chunks und Schnittebene, Voxel-Raycast zum Bauen ohne Physik-Collider |
| `VoxelCore.Tests/` | 13 Unit-Tests: Quad-Zahlen, Greedy-Merge, keine Flächen an Chunk-Grenzen, Dirty-Markierung, negative Koordinaten, Schnittebene mit geschlossenem Deckel, Dreiecks-Wicklung, Determinismus, Raycast |
| `Bench/` | CPU-Messung ohne Rendering: Generierung, Meshing, Blockänderung inkl. Remesh, Dreiecke, Speicher |
| `godot/` | Viewer (Godot 4.7.2, C#, Mobile-Renderer): isometrische 2,5D-Kamera und Ego-Kamera, Gamepad und Maus/Tastatur über abstrakte Aktionen, Blöcke setzen/abbauen, Schnittebene, feste Foveation per Variable Rate Shading, Live-Anzeige und Messlauf |

## Ergebnisse im Cloud-Container (nur CPU)

Gemessen mit `dotnet Bench.dll <Fläche>` auf 4 logischen CPUs (x86-64, Linux, .NET 8). Das ist **weder Alex' PC noch die Steam Frame**. Die Werte zeigen nur Größenordnungen.

**2,5D-Ausschnitt 128 × 128 × 128 m (64 Chunks):**

| Messgröße | p50 | p95 | max |
|---|---|---|---|
| Generierung pro Chunk (ms, 1 Thread) | 0,74 | 3,75 | 6,46 |
| Meshing pro Chunk (ms, 1 Thread) | 2,82 | 6,50 | 7,17 |
| Blockänderung inkl. Remesh (ms) | 2,19 | 4,20 | 9,32 |

Alle 64 Chunks parallel gemesht: 59 ms. Dreiecke: 73.586 ohne Schnitt, 49.530 mit Schnitt bei y = 40. Voxeldaten: 4,0 MB.

**Ego-Sichtweite, Fläche 512 × 512 × 128 m (1024 Chunks):**

| Messgröße | p50 | p95 | max |
|---|---|---|---|
| Generierung pro Chunk (ms, 1 Thread) | 0,43 | 1,50 | 6,61 |
| Meshing pro Chunk (ms, 1 Thread) | 1,34 | 2,59 | 14,89 |
| Blockänderung inkl. Remesh (ms) | 1,46 | 3,00 | 8,49 |

Alle 1024 Chunks parallel gemesht: 411 ms. Dreiecke: 1.297.092 ohne Schnitt. Voxeldaten: 64,1 MB.

## Einordnung

- **2,5D passt ins Budget:** Rund 74.000 Dreiecke für den ganzen Ausschnitt liegen weit unter 750.000.
- **Ego-Ansicht braucht LOD:** 1,3 Mio. Dreiecke für 512 × 512 m liegen über dem Budget. Frustum-Culling zeichnet davon nur einen Teil, aber für Sichtweiten über ca. 250 m sind vereinfachte Fern-Chunks nötig.
- **Blockänderungen sind schnell:** p95 3–4 ms auf diesem Rechner, Ziel < 50 ms. Selbst bei einem 2–3× langsameren Kern auf der Steam Frame bleibt Luft. Remesh einer Änderung läuft derzeit im Hauptthread und kostet damit Framezeit. Für 11,11 ms gehört das in einen Hintergrund-Thread.
- **Schnittebene neu zu meshen** kostet für 64 Chunks ca. 60 ms auf 4 Kernen, also einen spürbaren Ruckler. Für das echte Spiel: nur betroffene Chunk-Schichten neu bauen.

## Nicht geprüft

Kein Start im Godot-Editor, kein Rendering, keine FPS, keine Draw Calls, keine Foveation-Wirkung. Das ist im Container nicht möglich. Der Viewer kompiliert gegen Godot.NET.Sdk 4.7.2 ohne Fehler und Warnungen.

## Schritte für Alex (am PC)

1. `spikes/S1-voxel/godot/project.godot` in Godot 4.7.2 .NET öffnen, **Build**, dann **F5**.
2. Bedienung: Tab oder Y wechselt Kamera, Q/E oder LB/RB dreht, Mausrad oder Trigger zoomt, linke Maustaste oder A setzt einen Block, rechte Maustaste oder B baut ab, C oder Steuerkreuz links schaltet die Schnittebene, Bild auf/ab oder Steuerkreuz hoch/runter verschiebt sie, F oder X schaltet die Foveation, M oder Start misst 30 Sekunden.
3. Messläufe von der Kommandozeile (Argumente nach `--`), je einmal mit und ohne Foveation (`--vrs=off`):
   - `-- --measure=60` (2,5D)
   - `-- --measure=60 --camera=ego --area=512 --view=256`
4. Die JSON-Dateien aus dem Godot-Benutzerordner (Pfad steht am Ende im Log) bitte unter `spikes/S1-voxel/results/` in einen PR legen.

## Bestanden, wenn (PC-Teil)

- Draw Calls ≤ 300 und Dreiecke ≤ 750.000 in 2,5D.
- Keine Risse an Chunk-Grenzen, Blockänderung sichtbar in < 50 ms.
- Für die Ego-Ansicht: Sichtweite, bei der das Dreiecksbudget gerade hält, ist bekannt.

Die 90 FPS auf der Steam Frame bleiben offen, bis S0 auf dem Gerät gelaufen ist.
