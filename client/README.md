# Client „Das Tal“ (Godot 4.7.2 .NET)

Der Client des Vertical Slice: zeigt das Tal in der isometrischen 2,5D-Ansicht, steuert die eigene Figur, baut Blöcke ab und setzt sie, zeigt NPCs und Mitspieler und spricht mit NPCs. Die ganze Spiellogik liegt auf dem Server (`src/`), der Client zeichnet nur und schickt Eingaben.

## Starten am PC

1. Server starten (eigenes Terminal, im Repo-Ordner):
   `dotnet run --project src/World.Server -c Release -- serve welt.db 7777`
2. `client/project.godot` in Godot 4.7.2 .NET öffnen, oben rechts **Build**, dann **F5**. Ohne Argumente verbindet sich der Client mit `127.0.0.1:7777` als Spieler 1.
3. Zweiter Spieler (anderer PC im LAN oder zweites Fenster): Godot mit Argumenten starten, z. B.
   `Godot --path client -- --server=192.168.1.20:7777 --id=2 --name=Bea`
   (im Editor unter *Projekt → Projekteinstellungen → Editor → Run → Main Run Args*).
4. Ohne eigenen Server: `-- --local` startet den Server im Client (lokaler Host nach D-014, Welt in `user://welt.db`).

Jeder Spieler braucht eine eigene `--id` (1 bis 999). Mit derselben Id wird ein zweiter Login abgelehnt.

## Bedienung

| Aktion | Tastatur/Maus | Gamepad |
|---|---|---|
| Gehen | WASD | linker Stick |
| Kamera drehen | Q / E | LB / RB |
| Zoom | Mausrad | Trigger |
| Abbauen | Rechtsklick | B |
| Setzen | Linksklick | A |
| Block wählen | R | Steuerkreuz rechts |
| Mit NPC sprechen (bis 6 m) | T, dann Frage tippen und Enter | X (fragt „Was ist passiert?“) |
| Schnittebene an/aus, verschieben | C, Bild auf/ab | Steuerkreuz links, hoch/runter |
| Foveation (VRS) an/aus | F | Back |
| Hilfe | F1 | Start |

Mit der Maus zielt der Cursor auf den Block unter dem Mauszeiger, mit dem Gamepad auf den Block zwei Meter vor der Figur. Gelb heißt in Reichweite, rot heißt zu weit weg.

## VR-Diorama

Das Tal als Tischmodell vor dir (D-011, zweiter Kameramodus). Start mit Headset über SteamVR oder eine andere OpenXR-Laufzeit:

```
Godot_v4.7.2-stable_mono_win64.exe --path client --xr-mode on -- --local --xr
```

Ohne verfügbares OpenXR startet der Client mit einem Hinweis im 2,5D-Modus.

| Aktion | Controller |
|---|---|
| Tisch verschieben und drehen | Griff mit einer Hand halten und bewegen |
| Tisch zoomen | Griff mit beiden Händen, Hände auseinander oder zusammen |
| Figur gehen | linker Stick (Richtung so, wie du auf den Tisch schaust) |
| Abbauen | rechter Trigger auf den Block, den der Strahl trifft |
| Setzen | rechts A |
| Block wählen | rechts B |
| Mit NPC sprechen | links X (fragt „Was ist passiert?“) |

Status und Antworten stehen auf einer Tafel hinter dem Tisch. Der Tisch folgt der eigenen Figur, Maßstab zu Beginn 1:120 (zoombar von 1:300 bis 1:8). Es gelten dieselben Bauregeln und dieselbe Reichweite wie im 2,5D-Modus, denn der Strahl wird über die Tischtransformation in Weltkoordinaten umgerechnet und nutzt denselben Voxel-Raycast. Foveation läuft in VR über OpenXR (Stufe 3, dynamisch), im 2,5D-Modus weiter über VRS.

Bewusst noch nicht drin: das Modell wird nicht am Tischrand abgeschnitten, kein Komfort-Vignetting, kein eigenes OpenXR-Aktionsschema (Godots Standardschema). Das kommt mit der Messung auf der Steam Frame (S6).

## Das Brücken-Szenario selbst spielen

Die Brücke liegt östlich vom Dorf (vom Start aus rund 80 m nach Osten). Baut die Bretter in der Mitte über die ganze Breite ab: Der Fischer am Westufer sieht zu, das Dorf schickt einen Holzfäller über die Furt im Süden, der Säger macht Bretter, der Baumeister repariert. Das dauert rund 9 Minuten. Danach den Fischer mit T fragen, was passiert ist.

## Was geprüft ist und was nicht

- Kompiliert gegen Godot.NET.Sdk 4.7.2 ohne Fehler und Warnungen.
- **Rauchtest mit echtem Godot 4.7.2 (headless)** gegen den Dedicated Server: verbunden, alle 98 Chunks des Sichtbereichs empfangen und gemesht, 24 NPCs mit Namen, ein Abbau-Befehl bestätigt. Derselbe Test mit `--local` (Server und SQLite im Client) ebenfalls bestanden. Aufruf: `-- --smoke=10`, Ergebnis steht in der Konsole als `SMOKE …`, Exit-Code 0 bei Erfolg.
- **VR-Rauchtest ohne Headset** (`-- --local --xr-sim --smoke=60`): simulierte Hände verschieben den Tisch um 10 cm und drehen ihn um 30°, spreizen beide Hände von 40 auf 60 cm (Maßstab × 1,5), zielen dann von oben auf einen Block neben der Figur; der Strahl trifft genau diesen Block und der Server bestätigt den Abbau. Ausgabe `SMOKE-XR grab=ok scale=ok ray=ok ack=Applied …`. Beide Rauchtests laufen in der CI.
- **Nicht geprüft:** wie es aussieht, VR mit echtem Headset (Tracking, Controller-Belegung, 90 FPS), wie es sich spielt, FPS mit echter GPU, Gamepad mit echter Hardware, Steam Frame. Das braucht dich am PC und später das Gerät (S0/S1).

## Aufbau

| Datei | Aufgabe |
|---|---|
| `scripts/Main.cs` | Verbindung, eigene Figur (gleiche Laufregeln wie der Server), Zielen, Bauen, Sprechen, `--smoke` |
| `scripts/WorldView.cs` | Chunks meshen (Greedy Mesher aus `World.Core`), höchstens 4 pro Frame, nächste zuerst, Wasser transparent |
| `scripts/CameraRig.cs` | Isometrische Kamera, folgt der Figur |
| `scripts/Diorama.cs` | VR-Tischmodell: Greifgesten, Strahl in Weltkoordinaten, Statustafel; echte und simulierte Hände |
| `scripts/Entities.cs` | NPCs und Mitspieler, interpoliert, mit Namen |
| `scripts/Hud.cs` | Status, Inventar, Hilfe, Fragefeld, Antworten |
| `scripts/LocalServer.cs` | Lokaler Host im Hintergrund-Thread |
| `scripts/InputSetup.cs`, `scripts/Foveation.cs` | Eingabeaktionen und VRS aus S1 |
