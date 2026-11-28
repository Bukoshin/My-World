# Spike S3 – Netzwerk

Frage aus `docs/ROADMAP.md`: Synchronisiert der Server Geländeänderungen für viele Spieler?

Abnahme: 20 Bot-Clients bei stabilem Server-Tick, Bandbreite pro Spieler im Rahmen von
50–100 Mbit/s Gesamt-Upload.

## Ergebnis

Bestanden (Cloud-Container, 4 vCPU x86-64, .NET 8, Server und Bots auf derselben Maschine über
Loopback, **nicht** Zielhardware und kein echtes LAN).

| Lauf (20 Bots) | Server-Tick p95 / max | Upload gesamt Mittel / Spitze | pro Spieler danach Mittel / max | Edit bis Bestätigung p50 / p95 | Abweichungen |
|---|---|---|---|---|---|
| 60 s, 2 Edits/s pro Bot | 1,6 / 40,6 ms | 1,1 / 14,0 Mbit/s | 32 / 248 kbit/s | 35 / 42 ms | 0 von 3.135 Chunks |
| 30 s, 10 Edits/s pro Bot | 5,4 / 16,8 ms | 1,6 / 14,4 Mbit/s | 36 / 256 kbit/s | 40 / 47 ms | 0 |
| 30 s, 1 % Verlust, 20 ms Verzögerung | 5,8 / 11,6 ms | 2,0 / 29,5 Mbit/s | 29 / 244 kbit/s | 63 / 115 ms | 0 |
| 30 s, 5 % Verlust, 40 ms Verzögerung (Stress) | 5,8 / 17,0 ms | 3,0 / 50,8 Mbit/s | 28 / 290 kbit/s | 112 / 711 ms | 0 |

- **Tick:** 20 Hz, kein Tick über 50 ms. Der langsamste Tick (40 ms) ist Tick 4, wenn alle
  20 Bots gleichzeitig beitreten und die ersten Chunks komprimiert werden.
- **Bandbreite:** Die Spitzen entstehen beim Beitritt (147 Chunks je Spieler, ca. 1,3 KB pro Chunk
  nach Brotli). Danach braucht ein Spieler im Mittel ca. 30 kbit/s. Selbst die Spitze bleibt im
  Normalfall unter 30 % der Untergrenze von 50 Mbit/s.
- **Konsistenz:** Am Ende vergleicht jeder Bot die Hashes aller seiner Chunks mit dem Server.
  In allen Läufen 0 Abweichungen. Negativkontrolle: Ein Bot, der Deltas ignoriert, wird erkannt.
- **Idempotente Befehle:** Bots senden 5 % ihrer Edits absichtlich doppelt. Jede Wiederholung wird
  als Duplikat erkannt und nicht zweimal angewendet (Idee aus #7).
- **Paketverlust:** LiteNetLib simuliert Verlust nur in Debug-Builds der Bibliothek. Deshalb gibt es
  ein eigenes UDP-Relais (`LossyProxy`), das tatsächlich 1 % bzw. 5 % der Pakete verwirft.

## Erkenntnisse für die Architektur

1. **Head-of-Line-Blocking:** Chunks, Deltas und Bestätigungen laufen über einen geordneten,
   zuverlässigen Kanal, damit ein Delta nie vor seinem Chunk ankommt. Bei 5 % Verlust wartet
   dadurch alles auf verlorene Chunk-Pakete: p95 0,7 s, max 2,4 s bis zur Bestätigung. Für das
   Spiel: Deltas und Chunks pro Region auf getrennte Kanäle legen oder Deltas mit Chunk-Version
   versehen, damit sie unabhängig ankommen dürfen. Lokale Vorhersage beim eigenen Spieler sowieso.
2. **Gleichzeitiger Beitritt** ist der teuerste Moment (CPU und Bandbreite). Das Komprimieren ist
   pro Tick auf 5 ms begrenzt und das Senden auf 16 Chunks pro Spieler und Tick. Bei 5 % Verlust
   treiben Wiederholungen die Spitze auf 50,8 Mbit/s. Ein globales Sendebudget fehlt noch.
3. Die Bandbreite für 20 Spieler ist kein Engpass. Der Engpass wird eher die Upload-Leitung bei
   Spielern über das Internet, nicht im LAN.

## Aufbau

- `NetSim/Protocol.cs` – Nachrichten, Weltlayout (512 × 512 × 96 m), Chunk-Kodierung (Brotli) und Hash.
- `NetSim/GameServer.cs` – autoritativer Server: prüft Edits (Reichweite 8 m, Abbau nur bei
  Block, Setzen nur in Luft), erkennt Wiederholungen über die Befehls-ID, sendet Deltas nur an
  Spieler, die den Chunk haben, streamt Chunks nach Entfernung (Sichtweite 3 Chunks = 96 m) und
  entlädt weit entfernte Chunks.
- `NetSim/BotClient.cs` – Bot: läuft herum, baut ab und setzt, hält eine lokale Kopie aller Chunks.
- `NetSim/LossyProxy.cs` – UDP-Relais mit Verlust und Verzögerung.
- `NetSim/Harness.cs` – feste Tick-Schleifen und Messwerte.
- `S3/Program.cs` – Messprogramm. `NetSim.Tests` – 5 Tests (Codec, Konsistenz, Wiederholungen,
  Negativkontrolle, 5 % Verlust).

Chunk-Kodierung ist hier eigenständig, weil S2 (#6) noch nicht gemergt ist. Beim Zusammenführen
sollte es einen gemeinsamen Codec geben.

## Ausführen

```bash
cd spikes/S3-network
dotnet test NetSim.Tests
dotnet build -c Release S3
dotnet S3/bin/Release/net8.0/S3.dll run 20 60            # 20 Bots, 60 s
dotnet S3/bin/Release/net8.0/S3.dll run 20 30 2 5 40     # mit 5 % Verlust und 40 ms Verzögerung
```

Im LAN (z. B. Server auf dem PC, Bots auf einem zweiten Rechner, UDP-Port 9050 freigeben):

```bash
dotnet S3/bin/Release/net8.0/S3.dll server 9050 120
dotnet S3/bin/Release/net8.0/S3.dll bots <IP des Servers> 9050 20 60
```

## Nicht gemessen

Echtes LAN oder WLAN, Internet, Server auf der Steam Frame (S7), Spielerbewegung mit Physik,
NPC-Synchronisation, Godot-Client.
