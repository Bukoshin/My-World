# Spike S3 – Netzwerk

Frage aus `docs/ROADMAP.md`: Synchronisiert der Server Geländeänderungen für viele Spieler?

Abnahme: 20 Bot-Clients bei stabilem Server-Tick, Bandbreite pro Spieler im Rahmen von
50–100 Mbit/s Gesamt-Upload.

## Ergebnis

Bestanden (Cloud-Container, 4 vCPU x86-64, .NET 8, Server und Bots auf derselben Maschine über
Loopback, **nicht** Zielhardware und kein echtes LAN).

| Lauf (20 Bots, 8 Weltkanäle) | Server-Tick p95 / max | Upload gesamt Mittel / Spitze | pro Spieler danach Mittel / max | Edit sichtbar p50 / p95 (laufendes Spiel) | Abweichungen |
|---|---|---|---|---|---|
| 60 s, 2 Edits/s pro Bot | 2,3 / 15,2 ms | 1,0 / 9,4 Mbit/s | 27 / 255 kbit/s | 39 / 46 ms | 0 |
| 60 s, 1 % Verlust, 20 ms Verzögerung | – | 1,4 / 26,9 Mbit/s | – | 100 / 109 ms | 0 |
| 60 s, 5 % Verlust, 40 ms Verzögerung (Stress) | – | 1,5 / 25,1 Mbit/s | – | 129 / 464 ms | 0 |

„Edit sichtbar“ ist die Zeit vom Senden eines Edits bis der Bot das Delta des Servers für genau
diesen Block angewendet hat. Ohne Verlust ist das Warten auf den nächsten Server-Tick (im Mittel
25 ms) plus Verarbeitung. Mit Verzögerung kommt die Laufzeit hin und zurück dazu (40 bzw. 80 ms).

- **Tick:** 20 Hz, kein Tick über 50 ms.
- **Bandbreite:** Die Spitzen entstehen beim Beitritt (147 Chunks je Spieler, ca. 1,3 KB pro Chunk
  nach Brotli). Ein gemeinsames Budget von 48 Chunks pro Tick für alle Spieler begrenzt sie. Danach
  braucht ein Spieler im Mittel ca. 30 kbit/s.
- **Konsistenz:** Am Ende vergleicht jeder Bot die Hashes aller seiner Chunks mit dem Server.
  In allen Läufen 0 Abweichungen. Negativkontrolle: Ein Bot, der Deltas ignoriert, wird erkannt.
- **Idempotente Befehle:** Bots senden 5 % ihrer Edits absichtlich doppelt. Jede Wiederholung wird
  als Duplikat erkannt und nicht zweimal angewendet (Idee aus #7). Die Befehlsnummer hängt am
  Spieler, nicht an der Verbindung: Nach einem Verbindungsabbruch sendet der Client alle
  unbestätigten Edits mit derselben Nummer erneut, und keiner wird doppelt angewendet (Test;
  mit Nummer pro Verbindung schlägt er fehl). Über einen Server-Neustart hinweg braucht das die
  Nummern im Spielstand; S2 speichert sie mit ihrer Wirkung, der Vertical Slice verbindet beides.
- **Paketverlust:** LiteNetLib simuliert Verlust nur in Debug-Builds der Bibliothek. Deshalb gibt es
  ein eigenes UDP-Relais (`LossyProxy`), das tatsächlich 1 % bzw. 5 % der Pakete verwirft.

## Erkenntnisse für die Architektur

1. **Paketverlust (Folgearbeit nach dem ersten Lauf):** Im ersten Lauf lagen alle Weltdaten und
   Bestätigungen auf einem geordneten Kanal. Bei 5 % Verlust kamen Bestätigungen bis 0,7 s (p95)
   und 2,4 s (max) zu spät. Vermutung war Head-of-Line-Blocking durch verlorene Chunk-Pakete.
   Umgesetzt:
   - **8 Weltkanäle:** Chunk, Deltas und Entladen eines Chunks laufen immer auf demselben Kanal
     (Kanal = Hash der Chunk-Position). Ein Delta kann seinen Chunk also nie überholen, aber
     verschiedene Chunks warten nicht mehr aufeinander. Die Prüfung am Ende läuft pro Kanal.
   - **Bestätigungen unabhängig:** eigener Kanal, ungeordnet zuverlässig.
   - **Gemeinsames Chunk-Budget** pro Tick für alle Spieler, reihum verteilt.

   Ergebnis, ehrlich: Head-of-Line-Blocking war nur ein kleiner Teil. Mit gleichem Budget und
   5 % Verlust im laufenden Spiel: 1 Kanal p95 521 ms / max 2,2 s, 8 Kanäle p95 464 ms / max 1,3 s.
   Der Rest ist die Wiederholzeit von LiteNetLib: Geht ein Paket verloren, wird es erst nach etwa
   zwei Laufzeiten erneut gesendet. Das lässt sich nur mit Redundanz (z. B. Deltas doppelt senden)
   weiter drücken, das lohnt sich erst nach Messungen in echten Netzen. Bei realistischen 1 %
   Verlust liegt p95 bei 109 ms. Für den eigenen Spieler zählt das ohnehin nicht: Der Client zeigt
   die eigene Änderung sofort an (Vorhersage) und korrigiert nur, wenn der Server ablehnt.
2. **Gleichzeitiger Beitritt** ist der teuerste Moment. Komprimieren ist pro Tick auf 5 ms begrenzt,
   Senden auf 16 Chunks pro Spieler und 48 Chunks für alle. Die Spitze bei 5 % Verlust sank damit
   von 50,8 auf 25 Mbit/s.
3. Die Bandbreite für 20 Spieler ist kein Engpass. Der Engpass wird eher die Upload-Leitung bei
   Spielern über das Internet, nicht im LAN.

## Absicherung gegen fehlerhafte oder böswillige Clients

Ergänzt nach dem Review von ChatGPT (PR #9):

- **Feste Spieler-Identität:** Der Handshake enthält Schlüssel und Spieler-ID (im Spiel kommt sie
  aus der Anmeldung). Eine zweite Verbindung für einen eingeloggten Spieler wird abgewiesen.
- **Bewegung serverseitig begrenzt:** Gemeldete Positionen werden auf 8 m/s seit der letzten Meldung
  begrenzt. Ein Teleport landet nicht am Ziel.
- **Edits geprüft:** Reichweite horizontal 8 m und vertikal 6 m ab der Standhöhe, die der Server
  selbst aus der Welt bestimmt; nur bekannte, setzbare Block-IDs. Nicht im Spike: Inventar (gibt es
  in S2), Werkzeuge, Rechte, Sichtlinie.
- **Kaputte Pakete:** Jede Nachricht wird vor dem Lesen auf ihre genaue Länge geprüft. Fehlerhafte
  Pakete werden verworfen und gezählt; nach 10 wird der Absender getrennt. Fuzz-Test mit zufälligen
  kurzen Paketen: Der Server läuft weiter und ein normaler Client bleibt konsistent.
- **Prüfantwort:** läuft pro Weltkanal (bei Sichtweite 3 etwa 18 Chunks je Teil, ca. 260 Byte),
  also weit unter den Paketgrenzen. Bei viel größerer Sichtweite würde LiteNetLib zuverlässige
  Pakete fragmentieren; gemessen ist das nicht.

## Aufbau

- `NetSim/Protocol.cs` – Nachrichten, Weltlayout (512 × 512 × 96 m), Chunk-Kodierung (Brotli) und Hash.
- `NetSim/GameServer.cs` – autoritativer Server: prüft Edits (Reichweite 8 m, Abbau nur bei
  Block, Setzen nur in Luft), erkennt Wiederholungen über die Befehls-ID, sendet Deltas nur an
  Spieler, die den Chunk haben, streamt Chunks nach Entfernung (Sichtweite 3 Chunks = 96 m) und
  entlädt weit entfernte Chunks.
- `NetSim/BotClient.cs` – Bot: läuft herum, baut ab und setzt, hält eine lokale Kopie aller Chunks.
- `NetSim/LossyProxy.cs` – UDP-Relais mit Verlust und Verzögerung.
- `NetSim/Harness.cs` – feste Tick-Schleifen und Messwerte.
- `S3/Program.cs` – Messprogramm. `NetSim.Tests` – 10 Tests (Codec, Kanalzuordnung, Konsistenz,
  Wiederholungen, Negativkontrolle, 5 % Verlust, Reconnect mit Wiederholung, doppelte Anmeldung,
  unzulässige Edits und Teleport, kaputte Pakete).

Chunk-Kodierung ist hier eigenständig, weil S2 (#6) noch nicht gemergt ist. Beim Zusammenführen
sollte es einen gemeinsamen Codec geben.

## Ausführen

```bash
cd spikes/S3-network
dotnet test NetSim.Tests
dotnet build -c Release S3
dotnet S3/bin/Release/net8.0/S3.dll run 20 60            # 20 Bots, 60 s
dotnet S3/bin/Release/net8.0/S3.dll run 20 60 2 5 40     # mit 5 % Verlust und 40 ms Verzögerung
dotnet S3/bin/Release/net8.0/S3.dll run 20 60 2 5 40 1   # zum Vergleich: alles auf einem Weltkanal
```

Im LAN (z. B. Server auf dem PC, Bots auf einem zweiten Rechner, UDP-Port 9050 freigeben):

```bash
dotnet S3/bin/Release/net8.0/S3.dll server 9050 120
dotnet S3/bin/Release/net8.0/S3.dll bots <IP des Servers> 9050 20 60
```

## Nicht gemessen

Echtes LAN oder WLAN, Internet, Server auf der Steam Frame (S7), Spielerbewegung mit Physik,
NPC-Synchronisation, Godot-Client.
