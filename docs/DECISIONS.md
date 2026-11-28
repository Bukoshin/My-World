# Entscheidungen

Jede Entscheidung bekommt eine Nummer und bleibt stehen. Wird sie geändert, kommt ein neuer Eintrag, der den alten ersetzt.

| Nr. | Datum | Entscheidung | Begründung | Status |
|---|---|---|---|---|
| D-001 | 2026-11-28 | **Darstellung 2,5D:** feste schräge/isometrische Kamera mit Zoom und Drehung in 90°-Schritten über einer echten 3D-Voxelwelt. Kein Ego- oder Third-Person-Modus. | Charme und Ressourcen (Alex). Bergbau, Tunnel, Statik und Flugreittiere verlangen trotzdem 3D-Daten. Für den Untergrund gibt es eine Schnittebene. | Entschieden |
| D-002 | 2026-11-28 | **Team:** Alex plus KI-Assistenten (Claude, ChatGPT). | Kleine Arbeitspakete, Tests als Sicherheitsnetz, gemeinsame Regeln in `AGENTS.md`. | Entschieden |
| D-003 | 2026-11-28 | **Ziel:** privates Projekt, eventuell später Steam. | Nur Abhängigkeiten mit freizügigen Lizenzen (MIT/BSD/Apache/zlib). Modelllizenz vor Wahl prüfen. Assets nur selbst erstellt oder CC0, Herkunft in `docs/ASSETS.md`. | Entschieden |
| D-004 | 2026-11-28 | **Eingabe:** volle Controller-Unterstützung ab dem ersten spielbaren Stand. | Eingaben nur über abstrakte Aktionen (Godot InputMap). Alle Menüs per Steuerkreuz. Bau-Cursor rastet am Voxelgitter ein. | Entschieden |
| D-005 | 2026-11-28 | **VR (Steam Frame):** Diorama-Ansicht über OpenXR, zuerst als PC-VR mit Streaming auf die Brille. | Die Steam Frame ist laut Valve primär für Streaming vom PC gebaut. Server und LLM bleiben auf dem PC. Eine eigenständige ARM64-Version ist offen, weil C#/.NET auf dem Gerät nicht dokumentiert ist. | Entschieden, Standalone offen |
| D-006 | 2026-11-28 | **Architektur:** engine-freier .NET-Simulationskern, eigenständiger Dedicated Server (Konsolenanwendung), Godot 4.6+ mit C# nur als Client. | Server muss headless laufen, Jahre simulieren und ohne Grafik testbar sein. Godot 4.6+ wegen Steam-Frame-Controllerprofil. | Vorschlag, wird durch Spikes S1–S6 bestätigt |
| D-007 | 2026-11-28 | **Netzwerk:** LiteNetLib statt ENet bzw. Godot High-Level-Multiplayer. | Reine .NET-Bibliothek, identisch in Server und Client nutzbar, nicht an den Scene-Tree gebunden. | Vorschlag, Spike S3 |
| D-008 | 2026-11-28 | **Persistenz:** SQLite (WAL) für Entitäten plus komprimierte Region-Dateien für Chunk-Deltas. PostgreSQL erst bei Bedarf. | Ein Serverprozess schreibt allein, 20 Spieler brauchen keinen Datenbankserver. Ein Format für Single- und Multiplayer. | Vorschlag, Spike S2 |
| D-009 | 2026-11-28 | **LLM:** llama.cpp-Server mit JSON-Schema-Ausgabe, Modell austauschbar, Start mit Qwen3 4B (4-Bit). LLM schlägt nur vor, die Simulation validiert. | Strukturierte, prüfbare Ausgaben. OpenAI-kompatible API erlaubt späteren Wechsel ohne Codeänderung. | Vorschlag, Spike S5 |
| D-010 | 2026-11-28 | **Voxelgröße:** 1 m für Terrain, feinere modulare Bauteile für Gebäude. | 0,5 m kostet 8× Speicher und Meshing pro Volumen. | Vorschlag, offen für Alex |

## Offene Fragen

- Läuft die LLM im Multiplayer auf dem Server oder pro Client?
- Wie lang ist ein Spieltag in Echtzeit, und altern NPCs sichtbar während einer Sitzung?
- Darf die LLM nur Dialogtext erzeugen oder auch Handlungen vorschlagen (mit Validierung)?
