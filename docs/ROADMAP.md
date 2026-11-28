# Roadmap

Stand: 2026-11-28. Die Roadmap wächst um eine funktionierende Kernschleife, nicht nach Systemkategorien. Jede Phase endet mit einem vorführbaren Gate. Zeitangaben fehlen bewusst.

| Phase | Ziel | Gate |
|---|---|---|
| 0 Entscheidungen | Regeln, Entscheidungen, Architektur, Roadmap im Repo | Dokumente gemergt, Spike-Plan freigegeben |
| 1 Spikes S1–S6 | Größte technische Risiken messen | Messprotokolle in `spikes/*/RESULTS.md`, Architektur bestätigt oder korrigiert |
| 2 Vertical Slice „Das Tal“ | Kernthese beweisen (siehe unten) | Brücken-Szenario läuft reproduzierbar mit 2–4 Spielern |
| 3 Lebendiges Dorf | Warenkreislauf Bauer → Müller → Bäcker, Tagesabläufe, Eigentum, einfache Beziehungen, Admin-UI | 30 simulierte Tage ohne Eingriff: Preise stabil, keine Duplikate |
| 4 Spielbarer RPG-Kern | Klassenlose Fähigkeiten, Inventar, Crafting, einfacher Kampf, Bausystem mit Statik, erste Kreaturen, VR-Diorama spielbar | Eine Stunde sinnvoll spielbar als Bauer, Schmied oder Abenteurer, mit Gamepad und in VR |
| 5 Region | Mehrere Siedlungen, Handelsroute, abstrakte Simulation entfernter Orte, hierarchische Wegfindung, 20-Spieler-Lasttest | Entspricht etwa dem MVP aus der Projektübergabe (§69) |
| 6+ Ausbau | Zähmung/Zucht, Flüssigkeiten, Jahreszeiten, Gilden, Politik, Königreiche, Modding | Eigenes Gate pro System |

## Spikes (Phase 1)

Wegwerf-Prototypen. Zielwerte sind Vorschläge und werden nach der ersten Messung justiert.

| Spike | Frage | Bestanden, wenn |
|---|---|---|
| S1 Voxel-Pipeline | Tragen C#-Meshing und Godot-Rendering die 2,5D-Ansicht? | 60 FPS bei ca. 128 × 128 m Ausschnitt inkl. Schnittebene auf RTX-2070-Klasse, Blockänderung in < 50 ms sichtbar, keine Risse an Chunk-Grenzen |
| S2 Persistenz | Bleiben Änderungen nach Absturz konsistent? | 100 harte Abbrüche ohne verlorene oder doppelte Gegenstände, Speicherwachstum bekannt |
| S3 Netzwerk | Synchronisiert der Server Geländeänderungen für viele Spieler? | 20 Bot-Clients bei stabilem Server-Tick, Bandbreite pro Spieler im Rahmen von 50–100 Mbit/s Gesamt-Upload |
| S4 NPC-Ebenen | Wechseln NPCs ohne Verlust zwischen den Ebenen? | 10.000 abstrakte + 100 aktive NPCs, kein Duplikat oder Verlust in automatisierten Wechseltests, Umweg nach Brückenzerstörung in < 1 s geplant |
| S5 Lokale LLM | Wie viel LLM passt auf eine RTX 2070 neben dem Spiel? | Dialogantwort startet in < 2 s, ≥ 95 % gültige JSON-Ausgaben, Spiel bleibt mit geladenem Modell flüssig |
| S6 VR-Diorama | Funktioniert das Tal als Tischmodell auf der Steam Frame (PC-Streaming)? | 15 Minuten ohne Übelkeit spielbar, Bildrate hält, Greifen/Drehen/Zoomen und Block setzen per Controller |

## Vertical Slice „Das Tal“ (Phase 2)

Umfang: ca. 1 × 1 km Voxel-Tal mit Fluss, ein Dorf mit 20–30 NPCs, eine Holzbrücke, ein Sägewerk, Blöcke abbauen und setzen, Speichern/Laden, Dedicated Server mit 2–4 Spielern im LAN, Gamepad-Steuerung, ein LLM-Dialog.

Gate-Szenario:

1. Ein Spieler zerstört die Brücke.
2. Ein NPC bemerkt den Schaden und speichert eine Erinnerung mit Täter.
3. Das Dorf plant die Reparatur und beschafft fehlendes Holz.
4. NPCs nehmen bis dahin einen Umweg.
5. Die Brücke wird mit denselben Bauregeln wie für Spieler wiederaufgebaut.
6. Der Spieler fragt einen NPC im freien Dialog, was passiert ist. Die Antwort stimmt mit der gespeicherten Erinnerung überein.
7. Nach hartem Server-Neustart ist der Zustand identisch.

Ohne LLM laufen Schritt 1–5 und 7 vollständig, Schritt 6 fällt auf vorgefertigte Antworten zurück.
