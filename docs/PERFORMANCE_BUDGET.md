# Leistungsbudget Steam Frame

Stand: 2026-11-28. Abgeleitet aus den veröffentlichten Eckdaten, **nicht gemessen**. Jede Zahl hier ist ein Planungswert, bis Spike S0 auf echter Hardware läuft. Die Messpflicht aus D-012 bleibt bestehen.

## Eckdaten

| Merkmal | Wert | Quelle |
|---|---|---|
| SoC | Snapdragon 8 Gen 3, ARM64, 4 nm | [vr.org](https://vr.org/steam-frame-specs), [PC Gamer](https://www.pcgamer.com/hardware/vr-hardware/steam-frame-specs-availability) |
| CPU | 8 Kerne: 1 × 3,4 GHz, 5 × 3,2 GHz, 2 × 2,3 GHz | PC Gamer |
| RAM | 16 GB LPDDR5X, geteilt mit GPU und System | vr.org (PC Gamer: LPDDR5) |
| Display | LCD, 2160 × 2160 pro Auge, 72–144 Hz (144 Hz experimentell) | vr.org, PC Gamer |
| Eye-Tracking | Ja, Foveated Rendering pro Spiel möglich | vr.org, PC Gamer |
| Leistungsaufnahme | ca. 20 W standalone bei voller Last, Akku ca. 21 Wh | PC Gamer (nach Valve), vr.org |
| Valves eigene Messlatte | „Frame Verified“ verlangt laut vr.org 72 FPS bei 1728 × 1728 pro Auge | vr.org (nicht auf einer Valve-Seite gesehen) |

## Was daraus folgt

**1. Unser Ziel liegt etwa doppelt so hoch wie Valves eigene Messlatte.** 90 FPS bei voller Auflösung sind 2 × 2160² × 90 ≈ 840 Megapixel pro Sekunde. Valves Standard (72 FPS bei 1728²) sind ≈ 430 Megapixel pro Sekunde. Deshalb startet die Planung mit Render-Maßstab 0,8 (1728² pro Auge) plus Foveated Rendering bei 90 FPS. Höher geht es erst, wenn Messungen Luft zeigen. D-012 verbietet Reprojektion als Ersatz, nicht eine geringere Renderauflösung.

**2. Akku und Wärme begrenzen den 60-Minuten-Test.** Bei ca. 20 W und ca. 21 Wh hält der Akku unter Volllast etwa eine Stunde. Der Abnahmelauf aus D-012 läuft deshalb zweimal: am Netzteil und auf Akku.

**3. Die Simulation teilt sich die CPU mit Rendering, Tracking und System.**

## Budget je Frame (90 FPS = 11,11 ms)

| Bereich | Planungswert | Messbar am PC? |
|---|---|---|
| GPU-Renderzeit | ≤ 9 ms (Rest für den Compositor) | Nein, nur auf dem Gerät |
| Hauptthread (Godot + Spiellogik) | ≤ 6 ms auf dem Gerät | Grob: am PC ≤ 2 ms anpeilen (Annahme: ein Kern des Snapdragon schafft etwa ein Drittel bis die Hälfte eines i9-13900K-Kerns, ungemessen) |
| Draw Calls | ≤ 300 pro Frame (mit Multiview für beide Augen) | Ja, Godot-Monitor `render/total_draw_calls_in_frame` |
| Dreiecke | ≤ 750.000 pro Frame | Ja, Godot-Monitor `render/total_primitives_in_frame` |
| Simulation (Server-Tick, NPCs, Chunk-Erzeugung) | Auf Hintergrund-Threads, höchstens 3 Kerne | Teilweise, CPU-Zeit pro Tick |
| Speicher gesamt (CPU + GPU) | ≤ 8 GB von 16 GB | Ja, Godot-Monitore für Speicher und VRAM |

Die Werte für Draw Calls und Dreiecke sind übliche Größenordnungen für mobile VR. Sie sind nicht von Valve und nicht gemessen. Sie werden nach S0 angepasst.

## Wie das bis zur Messung auf der Brille hilft

Draw Calls, Dreiecke und Speicher hängen nicht von der Hardware ab. Sie lassen sich am PC messen und gegen dieses Budget prüfen. Spike S1 gibt sie deshalb zusätzlich aus. Die GPU-Zeit und die tatsächlichen 90 FPS kann nur ein Lauf auf der Steam Frame bestätigen. Bis dahin gilt keine Leistungsaussage als belegt.
