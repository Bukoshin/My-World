# Client „Das Tal“ (Godot 4.7.2 .NET)

Der Client des Vertical Slice: zeigt das Tal standardmäßig in 2,5D und optional in Ego-Perspektive, steuert die eigene Figur, baut Blöcke ab und setzt sie, zeigt NPCs und Mitspieler und spricht mit NPCs. Die ganze Spiellogik liegt auf dem Server (`src/`), der Client zeichnet nur und schickt Eingaben.

## Landschaft

Eine neu angelegte Welt umfasst 1.024 × 1.024 Blöcke. Vom Dorf aus liegen ein See im Westen und ein weiterer südöstlich hinter dem Wald. Zwei Gebirgszüge begrenzen das Tal im Nordwesten und Nordosten. Der Fluss führt nach Süden zur sandigen Meeresküste. Bestehende Welten behalten die Landschaft ihrer gespeicherten Generatorversion. Für die erweiterte Landschaft am lokalen Host einen freien Weltslot wählen.

Für die größere Welt gilt als Abnahmekriterium: Regionsgrenzen sind bei voller Laufgeschwindigkeit ohne Ladebildschirm, erzwungenen Halt oder sichtbare Geländelücke in beide Richtungen passierbar. Der Client muss Gelände einschließlich Kollision über die Grenze hinweg vorladen und die bisherige Region so lange verfügbar halten, wie sie in Reichweite ist. Der Test umfasst auch den Übergang im LAN. Das bestehende Chunk-Streaming dient als Grundlage.

## Windows-PC-Vorschau

Die [Startanleitung](PC-VORSCHAU.md) beschreibt den Doppelklick-Start und den LAN-Beitritt. Der Windows-Export nutzt den Preset `Windows PC` mit Godot 4.7.2 .NET und den passenden .NET-Exportvorlagen. Die separate C#-Solution im Client-Verzeichnis wird vom Godot-Exporter benötigt.

Lokal geprüft wurden der Windows-x64-Release-Export, 35 xUnit-Tests und drei Headless-Starts der exportierten EXE. Der Client bestätigte je einen Abbau-Befehl im eingebauten Host, am Dedicated Server und als zweiter Client am per Standardstart geöffneten Host. Jeder Client lud 98 gemeshte Chunks und 24 NPCs. Im Test mit zwei Clients erschien außerdem der Mitspieler. Grafik, Gamepad am Gerät und mehrere physische PCs stehen noch aus.

## Starten am PC

1. Server starten (eigenes Terminal, im Repo-Ordner):
   `dotnet run --project src/World.Server -c Release -- serve welt.db 7777`
2. `client/project.godot` in Godot 4.7.2 .NET öffnen, oben rechts **Build**, dann **F5**. Ohne Argumente verbindet sich der Client mit `127.0.0.1:7777` als Spieler 1.
3. Zweiter Spieler (anderer PC im LAN oder zweites Fenster): Godot mit Argumenten starten, z. B.
   `Godot --path client -- --server=192.168.1.20:7777 --id=2 --name=Bea`
   (im Editor unter *Projekt → Projekteinstellungen → Editor → Run → Main Run Args*).
4. Ohne eigenen Server: `-- --local` startet den Server im Client (lokaler Host nach D-014, Welt in `user://welt.db`).

Jeder Spieler braucht eine eigene `--id` (1 bis 999). Mit derselben Id wird ein zweiter Login abgelehnt.

## Charakterauswahl

Beim ersten Start einer Id erscheint die Auswahl: Volk (Mensch, Katzenmensch, Elf, Zwerg, Ork) und eines von vier Aussehen, mit drehender Vorschaufigur. Bedienung mit Maus, Pfeiltasten und Enter oder mit Steuerkreuz und A. Die Wahl wird lokal in `user://profil.cfg` gemerkt und beim Login an den Server geschickt. Der Server prüft sie und speichert sie beim ersten Betreten; danach gilt immer die gespeicherte Wahl, auch nach Neuverbindung oder Neustart. Ohne Auswahlseite geht es mit `-- --people=elf --look=2` (deutsche oder englische Namen oder 0 bis 4, Aussehen 0 bis 3). Alte Spielstände laden alle Spieler als Menschen. Völker haben bewusst noch keine Boni.

## Bedienung

| Aktion | Tastatur/Maus | Gamepad |
|---|---|---|
| Gehen | WASD | linker Stick |
| Umsehen in Ego | Maus | rechter Stick |
| Ansicht wechseln | F3 | Back |
| Kamera in der Übersicht drehen | Q / E | LB / RB |
| Zoom | Mausrad | Trigger |
| Abbauen | Rechtsklick | B |
| Unter der eigenen Figur abbauen | V | Rechten Stick drücken |
| Setzen | Linksklick | A |
| Block wählen | R | Steuerkreuz rechts |
| Mit NPC sprechen (bis 6 m) | T, dann Frage tippen und Enter | X (fragt „Was ist passiert?“) |
| Tier annehmen, Eier oder Wolle holen (bis 2,5 m) | G | Y |
| Schnittebene an/aus, verschieben | C, Bild auf/ab | Steuerkreuz links, hoch/runter |
| Foveation (VRS) an/aus | F | Back |
| Hilfe | F1 | Start |

In Ego zielen Maus und Gamepad über das Fadenkreuz in Bildschirmmitte. In der Übersicht zielt die Maus auf den Block unter dem Zeiger und das Gamepad auf den Block zwei Meter vor der Figur. Gelb heißt in Reichweite, rot heißt zu weit weg.

## Das Brücken-Szenario selbst spielen

Die Brücke liegt östlich vom Dorf (vom Start aus rund 80 m nach Osten). Baut die Bretter in der Mitte über die ganze Breite ab: Der Fischer am Westufer sieht zu, das Dorf schickt einen Holzfäller über die Furt im Süden, der Säger macht Bretter, der Baumeister repariert. Das dauert rund 9 Minuten. Danach den Fischer mit T fragen, was passiert ist.

## Was geprüft ist und was nicht

- Kompiliert gegen Godot.NET.Sdk 4.7.2 ohne Fehler und Warnungen.
- **Rauchtest mit echtem Godot 4.7.2 (headless)** gegen den Dedicated Server: verbunden, alle 98 Chunks des Sichtbereichs empfangen und gemesht, 24 NPCs mit Namen, ein Abbau-Befehl bestätigt. Derselbe Test mit `--local` (Server und SQLite im Client) ebenfalls bestanden. Aufruf: `-- --smoke=10`, Ergebnis steht in der Konsole als `SMOKE …`, Exit-Code 0 bei Erfolg.
- **Charakterauswahl im Rauchtest:** `-- --local --smoke=N` bedient die Auswahlseite nur mit Gamepad-Aktionen und erwartet Elf mit Aussehen 3 (`SMOKE-PEOPLE … ok=True`).
- **Nicht geprüft:** wie es aussieht, wie es sich spielt, FPS mit echter GPU, Gamepad mit echter Hardware, Steam Frame. Das braucht dich am PC und später das Gerät (S0/S1).

## Aufbau

| Datei | Aufgabe |
|---|---|
| `scripts/Main.cs` | Verbindung, eigene Figur (gleiche Laufregeln wie der Server), Zielen, Bauen, Sprechen, `--smoke` |
| `scripts/WorldView.cs` | Chunks meshen (Greedy Mesher aus `World.Core`), höchstens 4 pro Frame, nächste zuerst, Wasser transparent |
| `scripts/CameraRig.cs` | Isometrische Kamera, folgt der Figur |
| `scripts/Entities.cs` | NPCs und Mitspieler, interpoliert, mit Namen; Mitspieler mit ihrer Volksfigur |
| `scripts/CharacterSelect.cs` | Auswahlseite für Volk und Aussehen, Maus, Tastatur und Gamepad |
| `scripts/Figures.cs` | Platzhalter-Silhouetten der fünf Völker aus einfachen Formen |
| `scripts/Hud.cs` | Status, Inventar, Hilfe, Fragefeld, Antworten |
| `scripts/LocalServer.cs` | Lokaler Host im Hintergrund-Thread |
| `scripts/InputSetup.cs`, `scripts/Foveation.cs` | Eingabeaktionen und VRS aus S1 |
