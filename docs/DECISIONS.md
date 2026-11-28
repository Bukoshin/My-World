# Entscheidungen

Jede Entscheidung bekommt eine Nummer und bleibt stehen. Wird sie geändert, kommt ein neuer Eintrag, der den alten ersetzt.

| Nr. | Datum | Entscheidung | Begründung | Status |
|---|---|---|---|---|
| D-001 | 2026-11-28 | **Darstellung 2,5D:** feste schräge/isometrische Kamera mit Zoom und Drehung in 90°-Schritten über einer echten 3D-Voxelwelt. Kein Ego- oder Third-Person-Modus. | Charme und Ressourcen (Alex). Bergbau, Tunnel, Statik und Flugreittiere verlangen trotzdem 3D-Daten. Für den Untergrund gibt es eine Schnittebene. | Ersetzt durch D-011 |
| D-002 | 2026-11-28 | **Team:** Alex plus KI-Assistenten (Claude, ChatGPT). | Kleine Arbeitspakete, Tests als Sicherheitsnetz, gemeinsame Regeln in `AGENTS.md`. | Entschieden |
| D-003 | 2026-11-28 | **Ziel:** privates Projekt, eventuell später Steam. | Nur Abhängigkeiten mit freizügigen Lizenzen (MIT/BSD/Apache/zlib). Modelllizenz vor Wahl prüfen. Assets nur selbst erstellt oder CC0, Herkunft in `docs/ASSETS.md`. | Entschieden |
| D-004 | 2026-11-28 | **Eingabe:** volle Controller-Unterstützung ab dem ersten spielbaren Stand. | Eingaben nur über abstrakte Aktionen (Godot InputMap). Alle Menüs per Steuerkreuz. Bau-Cursor rastet am Voxelgitter ein. | Entschieden |
| D-005 | 2026-11-28 | **VR (Steam Frame):** Diorama-Ansicht über OpenXR, zuerst als PC-VR mit Streaming auf die Brille. | Die Steam Frame ist laut Valve primär für Streaming vom PC gebaut. Server und LLM bleiben auf dem PC. Eine eigenständige ARM64-Version ist offen, weil C#/.NET auf dem Gerät nicht dokumentiert ist. | Ersetzt durch D-012 |
| D-006 | 2026-11-28 | **Architektur:** engine-freier .NET-Simulationskern, eigenständiger Dedicated Server (Konsolenanwendung), Godot 4.6+ mit C# nur als Client. | Server muss headless laufen, Jahre simulieren und ohne Grafik testbar sein. Godot 4.6+ wegen Steam-Frame-Controllerprofil. | Vorschlag, hängt seit D-012 von Spike S0 ab |
| D-007 | 2026-11-28 | **Netzwerk:** LiteNetLib statt ENet bzw. Godot High-Level-Multiplayer. | Reine .NET-Bibliothek, identisch in Server und Client nutzbar, nicht an den Scene-Tree gebunden. | Vorschlag, Spike S3 |
| D-008 | 2026-11-28 | **Persistenz:** SQLite (WAL) für Entitäten plus komprimierte Region-Dateien für Chunk-Deltas. PostgreSQL erst bei Bedarf. | Ein Serverprozess schreibt allein, 20 Spieler brauchen keinen Datenbankserver. Ein Format für Single- und Multiplayer. | Vorschlag, Spike S2 |
| D-009 | 2026-11-28 | **LLM:** llama.cpp-Server mit JSON-Schema-Ausgabe, Modell austauschbar, Start mit Qwen3 4B (4-Bit). LLM schlägt nur vor, die Simulation validiert. | Strukturierte, prüfbare Ausgaben. OpenAI-kompatible API erlaubt späteren Wechsel ohne Codeänderung. | Vorschlag, Spike S5 |
| D-010 | 2026-11-28 | **Voxelgröße:** 1 m für Terrain, feinere modulare Bauteile für Gebäude. | 0,5 m kostet 8× Speicher und Meshing pro Volumen. | Vorschlag, offen für Alex |
| D-011 | 2026-11-28 | **Darstellung (ersetzt D-001):** Alle Kameramodi sind verbindlich: isometrische 2,5D-Kamera, Ego- und Third-Person, VR-Diorama und immersives Ego-VR, über einer echten 3D-Voxelwelt. Wechsel der Perspektive ist Entwicklungsziel. | Nutzerentscheidung von Alex (GDD 1.0, bestätigt im Projekt-Thread). Folge: vier Kamera-, UI- und Eingabeschemata, Komfort-Lokomotion für immersives VR, LOD und Sichtweite für Ego-Ansicht. Umsetzungsreihenfolge siehe `docs/ROADMAP.md`. | Entschieden |
| D-012 | 2026-11-28 | **Steam Frame (ersetzt D-005):** Native ARM64-Standalone-Version auf der Steam Frame, mit VR und ohne VR (virtueller Bildschirm), jeweils mindestens 90 native FPS ohne Reprojektion als Ersatz. PC-VR-Streaming zusätzlich. Die Steam Frame ist Performance-Referenz für alle Plattformen, es gibt keine abgespeckte Spielversion. | Nutzerentscheidung von Alex (GDD 1.0, bestätigt im Projekt-Thread). Folgen: 11,11 ms Framebudget für alle Modi auf mobilem SoC. Auch die PC-Version ist an dieses Inhaltsbudget gebunden (Sichtweite, NPC-Dichte in aktiven Zonen, Physik), nur Grafikprofile skalieren. Die lokale LLM läuft nicht auf dem Headset, dort gelten Fallback-Dialoge. Godot C#/.NET auf ARM64 ist von Valve nicht dokumentiert und wird vor weiterem Code in Spike S0 geprüft. | Entschieden, Machbarkeit offen (S0) |

## Offene Fragen

- **Standalone-Server:** Wer simuliert Welt, NPCs und Wirtschaft, wenn die Steam Frame ohne PC läuft? Lokal auf dem Headset neben 90-FPS-Rendering, oder ist die Brille dann nur Client zu einem PC/Dedicated Server? Bestimmt CPU-Budget und Architektur.
- **Reihenfolge der Kameramodi:** Vorschlag in `docs/ROADMAP.md`, Bestätigung durch Alex offen.
- Läuft die LLM im Multiplayer auf dem Server oder pro Client?
- Wie lang ist ein Spieltag in Echtzeit, und altern NPCs sichtbar während einer Sitzung?
- Darf die LLM nur Dialogtext erzeugen oder auch Handlungen vorschlagen (mit Validierung)?
