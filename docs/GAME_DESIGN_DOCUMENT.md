# My-World / Unwritten Realms – GDD 1.0 (Review-Entwurf)
Stand 2026-11-28. Verbindliche Nutzeranforderungen und vorgeschlagene Umsetzung getrennt. Maßgeblich sind D-011 bis D-013 in docs/DECISIONS.md (PR #1); D-001/D-005 sind ersetzt. Keine Leistungsnachweise bisher.

## Vision
Fantasy-Lebens- und Weltsimulator, klassenloses Open-World-RPG mit klassischen MMORPG-Elementen. Alles soll möglich sein, nichts verpflichtend. Welt existiert unabhängig vom Spieler. Ein bis 20 Spieler, Singleplayer offline, LAN und selbst gehosteter Dedicated Server. Keine vorgeschriebene Hauptgeschichte. Ein gemeinsamer Spielstand und gemeinsame Regeln für alle Perspektiven.

## Plattform und Darstellung (verbindlich)
Echte 3D-Voxelwelt mit isometrischer 2,5D-Kamera, Ego- und Third-Person-Kamera, VR-Diorama und immersivem Ego-VR. Wechsel der Perspektiven als Entwicklungsziel. Retro-Low-Poly/Pixeltexturen als Stilvorschlag. Vollständige Controller-Bedienung sämtlicher Menüs und Spielmechaniken, zusätzlich Maus/Tastatur und VR-Controller; frei belegbare abstrakte Aktionen. Steam Frame nativ ARM64 standalone sowohl VR als auch Non-VR (virtueller Bildschirm), jeweils 90 native FPS als Mindestanforderung, nicht durch Reprojektion ersetzt. PC-VR-Streaming zusätzlich. Steam Frame ist Performance-Referenz für alle Plattformen; Windows/Linux und Steam Deck als weitere Ziele. Grafikprofile skalieren, Spielumfang bleibt gleich. Gemeinsame Simulation; Crossplay zwischen Perspektiven als Ziel. Offline lokal ohne GPU-LLM funktionsfähig. Native ARM64-Toolchain und tatsächliche Geräteperformance noch nicht nachgewiesen; Engine-Wahl davon abhängig.

## Welt und Bauen
Prozedural, persistent, vollständig veränderbar wie Minecraft: Gelände, Berge, Höhlen, Minen, Flüsse, Siedlungen, Dungeons, Straßen, Brücken, Gebäude; abbauen, graben, terraformen, bauen und zerstören. Keine automatischen Resets. Seed plus gespeicherte Änderungen, versionierter Generator. Minecraft-artige einfache Platzierung, modulare Bauteile, Möbel, Blaupausen; Valheim-inspirierte Tragfähigkeit, Fundamente, Materialeigenschaften, Einsturz, Feuer, fallende Bäume, Schwerkraft, Projektile, Wasser und Transportphysik. Dynamische Flüssigkeiten lokal detailliert, fern abstrahiert als Umsetzungsvorschlag. Wetter regional, Tag/Nacht, vier Jahreszeiten mit Auswirkungen auf Landwirtschaft, Handel, Reisen, Tiere, NPCs und Magie. Biome, Kontinente, Inseln, unterirdische Welten, dynamische Ökologie und Ressourcen. Zielgröße 400 × 400 km, bis 1 Mio. NPCs, 100+ Berufe, 10 Rassen, 12 Königreiche sind ambitionierte Planungsgrößen, keine Garantien.

## Charakter und RPG
Keine Klassen; Fähigkeiten durch Nutzung, freie Kombinationen aus Nahkampf, Fernkampf, Magie, Handwerk, Handel, Landwirtschaft, Diplomatie, Heimlichkeit und Führung. Charaktergestaltung, Rassen, Ausrüstung, Inventar, Traglast, Beute, Seltenheiten, Talente, Titel, Erfolge, kosmetische Anpassungen. Kampf mit Blocken, Parieren, Ausweichen, Ausdauer, Fernkampf, Magie, Beschwörungen, Heilung, Reittieren und Belagerung. Dungeons, Raids, Weltbosse, optionale PvP-Arenen. Einfache HUD/Hotbar, keine Sims-artige Pflicht zur Pflege vieler Bedürfnisse. Hunger/Durst/Überleben konfigurierbar; Essen und Schlaf vorzugsweise Boni. Tod, Alterung, Nachfolge und Schnellreise im Detail offen.

## Lebenswege und Wirtschaft
Jeder kann Bauer, Schmied, Bäcker, Müller, Händler, Handwerker, Fischer, Jäger, Bergmann, Baumeister, Wirt, Forscher, Magier, Soldat, Adliger oder andere Berufe werden, mehrere gleichzeitig oder wechselnd. Landwirtschaft, Viehhaltung, Produktionsketten, Craftingstationen, Rezepte, Werkzeuge, Rohstoffe, NPC-Angestellte, Delegation. Eigentum an Häusern, Höfen, Läden, Werkstätten, Lagern, Minen, Tavernen, Burgen und Siedlungen; kaufen, verkaufen, vermieten, ausbauen, Unternehmen gründen. Regionale Waren, echte Nachfrage/Angebot, physischer Warentransport, Karawanen, Schiffe, Lasttiere, Risiken, Zölle und Handelsverträge. Regionale Auktionshäuser mit Geboten, Sofortkauf, Kaufaufträgen, Gebühren, NPC- und Spielerangeboten; kein verpflichtender globaler Soforttransport. Handelsimperien, Banken, Gildenbanken, Gilden, Gruppen, Handel und optionales PvP. Dating, Freundschaft, gegenseitige Zustimmung, Heirat zwischen Erwachsenen, NPC- und Spielerbeziehungen, Scheidung, Kinder/Adoption, Familien, Erbe und Dynastien; keine täglichen Pflichtinteraktionen.

## Kreaturen
Alle Kreaturenarten von Maus bis mächtigstem Wesen grundsätzlich zähmbar bzw. bei intelligenten Wesen freiwillig als Partner gewinnbar. Unterschiedliche Methoden: Vertrauen, Füttern, Aufzucht, Training, Rituale, Verhandlung. Haustiere, Reit-/Flug-/Lasttiere, Kampfgefährten, Wachtiere, Zucht, Handel, Ställe, Ausrüstung und Aufgaben. Individuelle Eigenschaften, Bindung und Fähigkeiten. Aktive Begleitergrenzen und Balancing offen.

## Autonome NPCs
Individuelle Identität, Persönlichkeit, Beruf, Besitz, Beziehungen, Erinnerungen, Wissen, Ziele und Loyalität. NPCs arbeiten, handeln, lernen, heiraten, gründen Familien, reisen, kämpfen, gründen Unternehmen, Gilden, Dörfer und Königreiche; können grundsätzlich dieselben Ziele wie Spieler erreichen. NPCs erkennen Schäden, planen und finanzieren Reparaturen, beschaffen reale Materialien, beauftragen Arbeiter, bauen mit denselben Regeln, erweitern Städte und gründen neue Siedlungen. Kein kostenloser Reset. Migration, Wachstum, Niedergang, kulturelle Baustile. Eigentumsgrenzen respektieren; Kriegs-/Offline-Schutz konfigurierbar. Drei Simulationsebenen als Vorschlag: abstrakt fern, aktive klassische KI lokal, optionales LLM für Dialog und komplexe Vorschläge. Ein konsistenter NPC-Datensatz; Wissen durch Beobachtung und Gerüchte, keine Allwissenheit. Lokale RTX 2070 als KI-Ziel, llama.cpp/Ollama und Qwen3 4B quantisiert als Kandidaten. Server validiert alle Vorschläge; Fallback ohne LLM. Welt läuft bei laufendem Server auch ohne Spieler, konfigurierbar.

## Quests, Politik und Geschichte
Optionale Haupt-/Nebenquests, Berufs-, Handels-, Bau-, Rettungs-, Beziehungs-, Gilden-, Dungeon-, Forschungs-, politische und dynamische Weltquests. Entstehen aus tatsächlichen Ereignissen; mehrere Lösungswege; NPCs und Spieler können sie annehmen und abschließen. Auftraggeber, Ressourcen, Belohnungen und Ziele ändern sich mit Weltzustand. Spieleraufträge, Anschlagtafeln, Gilden; Escrow als Vorschlag. Weltchronik wichtiger Ereignisse. Eigene Königreiche bis Weltherrschaft möglich, auch durch NPCs. Wahl, Erbe, Diplomatie, Handel, Rebellion, Eroberung; Steuern, Gesetze, Verwaltung, Minister, Armeen, Versorgung, Belagerungen, Grenzen, Religion, Kriminalität, Gerichte, Forschung, Seefahrt. Weltherrschaft beendet Spiel nicht. Keine unzerstörbaren Story-NPCs als Standard.

## Technik und Qualität
Server-authoritativ, gemeinsame Aktionen für alle Eingaben, persistente Welt, Schutz vor Duplikation, Backups/Restore, Modding und datengetriebene Inhalte, Admin-UI. Claudes engine-freier .NET-Kern, Godot C#, LiteNetLib, SQLite/Region-Dateien und 32³ Chunks sind Kandidaten aus PR #1, nicht final. ARM64 und x86-64 früh testen. Chunk-Streaming, Greedy Meshing, LOD, Culling, Instancing, asynchrone Jobs, dynamische Auflösung und unterstütztes Foveated Rendering evaluieren. Keine separate abgespeckte Spielversion. Serverlast separat von Client-Rendering messen. Native 90 FPS = 11,11 ms Framebudget; Messung auf echter Steam Frame, alle Kameramodi, repräsentative Voxeländerungen, NPCs, Wetter, UI und Netzwerk, 60 Minuten einschließlich Thermik; Auflösung, Rendermaßstab, Szene, Framezeiten/Perzentile, dropped/reprojected frames dokumentieren. Exakte Szenenlast und Abnahmeschwellen zusätzlich festlegen. Keine erfundenen Messwerte. Offline-Simulation separat testen.

## Roadmap
Phase 0 Dokumentation und Entscheidungen konsolidieren; Phase 1 technische Spikes aus PR #1 erweitern um ARM64-Standalone, alle Kameramodi und 90 FPS; Phase 2 Vertical Slice Das Tal: Brücke zerstören, NPC erkennt Schaden, beschafft Holz, repariert, Umweg, Dialog, Neustart-Persistenz. Danach lebendiges Dorf, RPG, regionale Wirtschaft, 20-Spieler-Lasttest, Ausbau aller Systeme. MVP-Größen und Zeitplan nach Messungen. Privatprojekt, später eventuell Steam; Lizenzprüfung aller Abhängigkeiten und Assets.

## Anforderungsregister (Traceability)
Status V = verbindlich, Z = Entwicklungsziel, P = Umsetzungsvorschlag, O = offen. Die ausführlichen Abschnitte oben bleiben erhalten.
| ID | Status | Anforderung / Entscheidung | Nachweis |
|---|---|---|---|
| R-PLAT-01 | V | Native ARM64 Steam Frame, VR und Non-VR, 90 native FPS | S0/S1/S6/S7 |
| R-PLAT-02 | V | Alle Kameramodi gemäß D-011 | S1/S6 |
| R-PLAT-03 | V | Volle Controller-Bedienung | Slice, UI-Tests |
| R-PLAT-04 | V | Foveation auch Non-VR gemäß D-013, abschaltbar; Wirkung hardwareabhängig | S0/S1/S6 |
| R-PLAT-05 | Z | Perspektivwechsel, Crossplay, PC-VR, weitere Plattformen | Integration |
| R-PLAT-06 | V | Dedicated Server primär; lokaler Simulationshost als Backup, Kapazität durch S7 prüfen | S7 |
| R-WORLD-01 | V | Vollständig editierbare persistente 3D-Welt | S1/S2 |
| R-WORLD-02 | V | Minecraft-artiger Bau, Valheim-inspirierte Statik | Slice |
| R-WORLD-03 | V | Wetter, Jahreszeiten, Tag/Nacht | Systemtests |
| R-WORLD-04 | Z | 400 × 400 km, 1 Mio. NPCs, weitere Zielgrößen | Skalierung |
| R-WORLD-05 | P | Sparse Chunks, Greedy Meshing, lokale Flüssigkeitssimulation | S1 |
| R-RPG-01 | V | Klassenlos, freie Fähigkeiten, klassische MMORPG-Elemente | RPG-Gate |
| R-RPG-02 | V | Freie Berufe, Eigentum, Unternehmen, Dating, Heirat | Dorf-Gate |
| R-RPG-03 | O | Tod, Alterung, Nachfolge, Schnellreise im Detail | Design |
| R-ECO-01 | V | Regionale Waren, Handel, Auktionen, Produktionsketten | Dorf/Region |
| R-NPC-01 | V | Autonome individuelle NPCs, gleiche grundsätzliche Lebenswege | S4 |
| R-NPC-02 | V | Reparatur, Erweiterung, Neugründung mit realen Ressourcen | Slice |
| R-NPC-03 | P | Drei Simulationsebenen, Utility AI, optionales LLM | S4/S5 |
| R-NPC-04 | V | Lokale KI als Ziel auf RTX 2070; Fallback ohne LLM | S5 |
| R-CREATURE-01 | V | Alle Arten zähmbar bzw. freiwillige Partnerschaft intelligenter Wesen | Systemtests |
| R-QUEST-01 | V | Dynamische Quests, mehrere Lösungen, Spieler/NPC-Aufträge | Slice |
| R-QUEST-02 | P | Escrow, konkrete Questmechanik | Design |
| R-POL-01 | V | Königreiche, Eroberung, Weltherrschaft | Ausbau |
| R-NET-01 | V | 1–20 Spieler, autoritative Simulation, Offline/LAN/Dedicated | S2/S3 |
| R-TECH-01 | P | Godot/.NET, LiteNetLib, SQLite, konkrete Voxelauflösung | S0–S3 |
| R-TECH-02 | V | Performance zuerst, keine abgespeckte Spielversion | alle Gates |

## Review-Präzisierungen
D-013: OpenXR-Foveation in VR und VRS im Non-VR-Modus, sofern unterstützt; abschaltbar, Wirkung und Bildqualität messen. Die gemeinsame Inhaltskomplexität muss das mobile Budget respektieren; Grafikprofile dürfen auf leistungsfähigen PCs höhere Sichtweite und Details ermöglichen, ohne Spielregeln zu verändern. S0 ist hartes Gate vor Produktionscode; isolierte Wegwerf-Spikes dürfen parallel Risiken untersuchen, ohne die Engine festzulegen. Reihenfolge laut ROADMAP als Vorschlag: isometrisch, VR-Diorama, Third-Person/Ego, immersives VR. Standalone-Rendering ist verbindlich, lokale Weltsimulation als Backup ist vorgesehen; Kapazität auf der Brille bleibt bis S7 offen. Kein LLM auf dem Headset eingeplant; Offline-Fallback-Dialoge, bei Serververbindung optional serverseitige LLM. Die genaue Crossplay- und Offline-Topologie bleibt offen.

## Nutzerentscheidung: Serverbetrieb
Dedicated Server ist der reguläre Host der autoritativen Welt; native Clients tragen nicht die vollständige Simulation. Lokaler Host als Offline-/Backup-Option mit gemeinsamem Simulationskern. S7 misst lokale Kapazität, nicht die grundsätzliche Serverentscheidung. LLM primär serverseitig, lokal optional bzw. Fallback. Automatisches Failover, Spielstandtransfer und lokale Spielerzahl sind offen; keine unkontrollierte Zusammenführung divergierender Spielstände. 90 FPS bleiben Ziel; lokale Backup-Last separat messen.
