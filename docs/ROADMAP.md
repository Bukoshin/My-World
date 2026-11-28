# Roadmap

Stand: 2026-11-28. Die Roadmap wächst um eine funktionierende Kernschleife, nicht nach Systemkategorien. Jede Phase endet mit einem vorführbaren Gate. Zeitangaben fehlen bewusst.

| Phase | Ziel | Gate |
|---|---|---|
| 0 Entscheidungen | Regeln, Entscheidungen, Architektur, Roadmap im Repo | Dokumente gemergt, Spike-Plan freigegeben |
| 1 Spikes S0–S7 | Größte technische Risiken messen | Messprotokolle in `spikes/*/RESULTS.md`, Architektur bestätigt oder korrigiert. S0 muss vor allen anderen bestanden sein |
| 2 Vertical Slice „Das Tal“ | Kernthese beweisen (siehe unten) | Brücken-Szenario läuft reproduzierbar mit 2–4 Spielern |
| 3 Lebendiges Dorf | Warenkreislauf Bauer → Müller → Bäcker, Tagesabläufe, Eigentum, einfache Beziehungen, Admin-UI | 30 simulierte Tage ohne Eingriff: Preise stabil, keine Duplikate |
| 4 Spielbarer RPG-Kern | Klassenlose Fähigkeiten, Inventar, Crafting, einfacher Kampf, Bausystem mit Statik, erste Kreaturen, Third-Person/Ego und immersives VR | Eine Stunde sinnvoll spielbar als Bauer, Schmied oder Abenteurer, mit Gamepad und in allen Kameramodi, 90 FPS nativ auf der Steam Frame |
| 5 Region | Mehrere Siedlungen, Handelsroute, abstrakte Simulation entfernter Orte, hierarchische Wegfindung, 20-Spieler-Lasttest | Entspricht etwa dem MVP aus der Projektübergabe (§69) |
| 6+ Ausbau | Zähmung/Zucht, Flüssigkeiten, Jahreszeiten, Gilden, Politik, Königreiche, Modding | Eigenes Gate pro System |

## Spikes (Phase 1)

Wegwerf-Prototypen. Zielwerte sind Vorschläge und werden nach der ersten Messung justiert. Seit D-012 gilt für alle Client-Spikes: Messung auf echter Steam Frame, nativ ARM64, 90 FPS = 11,11 ms Framebudget, keine Reprojektion als Ersatz. Protokolliert werden Auflösung, Rendermaßstab, Framezeiten mit Perzentilen (p50/p95/p99), verworfene und reprojizierte Frames, über 60 Minuten inklusive Thermik.

| Spike | Frage | Bestanden, wenn |
|---|---|---|
| S0 Toolchain Steam Frame | Läuft ein Godot-4.7-C#-Projekt nativ auf der Steam Frame (Linux ARM64, alternativ Android), mit OpenXR und ohne VR? | Leere Szene plus einfacher C#-Code läuft als natives ARM64-Build auf dem Gerät, in VR und als virtueller Bildschirm, mit 90 FPS und gemessenem .NET-Overhead (Startzeit, GC-Pausen). Fällt C# aus, wird D-006 neu entschieden, bevor weiterer Code entsteht |
| S1 Voxel-Pipeline | Tragen C#-Meshing und Godot-Rendering alle Kameramodi auf der Steam Frame? | 90 FPS nativ auf der Steam Frame in 2,5D (ca. 128 × 128 m Ausschnitt inkl. Schnittebene) und in Ego-Ansicht mit festzulegender Sichtweite. Blockänderung in < 50 ms sichtbar, keine Risse an Chunk-Grenzen. Zusätzlich Referenzwerte auf PC |
| S2 Persistenz | Bleiben Änderungen nach Absturz konsistent? | 100 harte Abbrüche ohne verlorene oder doppelte Gegenstände, Speicherwachstum bekannt |
| S3 Netzwerk | Synchronisiert der Server Geländeänderungen für viele Spieler? | 20 Bot-Clients bei stabilem Server-Tick, Bandbreite pro Spieler im Rahmen von 50–100 Mbit/s Gesamt-Upload |
| S4 NPC-Ebenen | Wechseln NPCs ohne Verlust zwischen den Ebenen? | 10.000 abstrakte + 100 aktive NPCs, kein Duplikat oder Verlust in automatisierten Wechseltests, Umweg nach Brückenzerstörung in < 1 s geplant |
| S5 Lokale LLM | Wie viel LLM passt auf eine RTX 2070 neben dem Spiel? | Dialogantwort startet in < 2 s, ≥ 95 % gültige JSON-Ausgaben, Spiel bleibt mit geladenem Modell flüssig. Auf der Steam Frame: Fallback-Dialoge ohne LLM funktionieren |
| S6 VR-Modi | Funktionieren VR-Diorama und immersives Ego-VR nativ auf der Steam Frame und per PC-Streaming? | 90 FPS nativ in beiden VR-Modi, 15 Minuten ohne Übelkeit spielbar (immersiv mit Komfort-Lokomotion), Greifen/Drehen/Zoomen und Block setzen per Controller |
| S7 Lokaler Host auf der Steam Frame | Wie viel Simulation (Server-Tick, NPCs, Chunk-Generierung) trägt der lokale Rückfallbetrieb (D-014) auf der Steam Frame neben 90-FPS-Rendering? | Messwerte liegen vor, daraus folgen die Grenzen des lokalen Betriebs (z. B. Spielerzahl, aktive NPCs, Sichtweite) |

## Reihenfolge der Kameramodi (Vorschlag, Bestätigung durch Alex offen)

Alle Modi sind verbindlich (D-011). Damit der Slice nicht vierfach gebaut wird, werden sie nacheinander umgesetzt, jeweils mit demselben Simulationskern:

1. Isometrische 2,5D-Kamera (Slice, Phase 2)
2. VR-Diorama (Ende Phase 2, nutzt dieselbe Kameralogik als Tischmodell)
3. Third-Person und Ego (Phase 4, mit Sichtweiten-LOD)
4. Immersives Ego-VR (Phase 4, mit Komfort-Lokomotion)

## Vertical Slice „Das Tal“ (Phase 2)

Umfang: ca. 1 × 1 km Voxel-Tal mit Fluss, ein Dorf mit 20–30 NPCs, eine Holzbrücke, ein Sägewerk, Blöcke abbauen und setzen, Speichern/Laden, Dedicated Server mit 2–4 Spielern im LAN, Gamepad-Steuerung, ein LLM-Dialog. Läuft mit 2,5D-Kamera auf PC und nativ auf der Steam Frame mit 90 FPS, dazu VR-Diorama.

Gate-Szenario:

1. Ein Spieler zerstört die Brücke.
2. Ein NPC bemerkt den Schaden und speichert eine Erinnerung mit Täter.
3. Das Dorf plant die Reparatur und beschafft fehlendes Holz.
4. NPCs nehmen bis dahin einen Umweg.
5. Die Brücke wird mit denselben Bauregeln wie für Spieler wiederaufgebaut.
6. Der Spieler fragt einen NPC im freien Dialog, was passiert ist. Die Antwort stimmt mit der gespeicherten Erinnerung überein.
7. Nach hartem Server-Neustart ist der Zustand identisch.

Ohne LLM laufen Schritt 1–5 und 7 vollständig, Schritt 6 fällt auf vorgefertigte Antworten zurück.
