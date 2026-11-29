# Das Tal – Windows-PC-Vorschau

Entpacke den gesamten Ordner und starte **Das Tal.exe**. Die Vorschau ist für Windows x64. Sie öffnet das Tal mit einem eingebauten Host und speichert unter `%APPDATA%\Unwritten Realms - Tal PC Preview\welt.db`.

## Im LAN spielen

1. Die Person, die hostet, startet **Das Tal.exe** und lässt das Spiel offen. Der Host verwendet UDP-Port 7777.
2. Die anderen öffnen PowerShell im entpackten Ordner und starten ihren Client mit der privaten LAN-Adresse des Hosts:

   ```powershell
   & '.\Das Tal.exe' -- --server=192.168.1.20:7777 --id=2 --name=Bea
   ```

3. Ersetzt die Beispieladresse durch die des Hosts und verwendet unterschiedliche IDs (2, 3, 4). Wenn Windows nach Netzwerkzugriff fragt, reicht der Zugriff im privaten Netzwerk. Der geschlossene Host beendet die gemeinsame Sitzung.

## Was ihr ausprobieren könnt

- WASD oder linker Stick zum Laufen. Rechtsklick oder B baut ab, Linksklick oder A setzt einen Block. Mit dem Mausrad oder den Triggern zoomst du. Mit V oder einem Druck auf den rechten Stick baust du direkt unter deiner Figur ab. F1 oder Start öffnet die Hilfe.
- Die Brücke liegt etwa 80 m östlich vom Dorf. Baut die Bretter mittig über die ganze Breite ab. Beobachtet, wie das Dorf reagiert und die Brücke mit selbst beschafftem Holz repariert.
- In der Nähe des Fischers öffnet T das Fragefeld. X auf dem Gamepad fragt „Was ist passiert?“. Die Vorschau antwortet aus gespeicherten NPC-Erinnerungen mit vorgefertigten Antworten.
- Nach der Reparatur das Spiel schließen und erneut öffnen, um den gespeicherten Zustand zu sehen.

Dies ist eine PC-Vorschau. Sichtprüfung, Gamepad-Spielgefühl und eine Partie auf mehreren PCs stehen als Spieltests aus.
