# R1 – WebSocket-Zugang: Protokollvertrag für R2

Stand: 2026-12-02. Auftrag: Issue #31. Branch `reboot/r1-websocket` (Basis `claude/slice-server`). Reversibler Spike zu D-015, keine Ablösung von Godot.

## Was R1 ändert und was nicht

- Der Dedicated Server bekommt **zusätzlich** einen WebSocket-Zugang. UDP (LiteNetLib) bleibt Byte für Byte gleich, alle bisherigen Tests laufen unverändert.
- Beide Wege enden in **derselben** Verarbeitung: `GameServer.Tick` liest UDP und WebSocket nacheinander im selben Thread, wendet Befehle an, simuliert, committet und veröffentlicht erst danach. Es gibt keine zweite Simulation und keinen zweiten Speicher.
- Neu ist nur die Grenze `IClientLink` (Server) bzw. `IServerLink` (Client) in `src/World.Net/Links.cs`. `ClientSession` kann jetzt auch über WebSocket verbinden und ist damit die Referenz für den TypeScript-Client.
- Keine neuen Pakete, nur `System.Net.WebSockets` aus .NET 8.

## Verbindung

| Punkt | Festlegung |
|---|---|
| Adresse | `ws://HOST:PORT/` (Pfad genau `/`). Kein TLS im LAN-Slice. |
| Start | `World.Server serve [db] [udpPort] --ws=PORT`. Standard-Bindung ist **127.0.0.1**. Fürs LAN ausdrücklich `--ws-bind=0.0.0.0` oder eine LAN-Adresse; der Server warnt dann. |
| Browser-Origin | Ohne `Origin`-Header (native Clients) erlaubt. Mit `Origin` nur `http(s)://localhost`, `127.0.0.1`, `[::1]` (jeder Port) und was mit `--ws-origin=URL` freigegeben ist. Sonst `403`. So kann keine fremde Webseite über den Browser des Spielers einen lokalen Server ansprechen. |
| Upgrade | HTTP/1.1 `GET /`, `Upgrade: websocket`, `Connection: Upgrade`, `Sec-WebSocket-Version: 13`, gültiger `Sec-WebSocket-Key`. Kopf höchstens 8 KiB (`431`), sonst `400`/`404`/`426`. Keine Subprotokolle, keine Erweiterungen (kein `permessage-deflate`). |
| Verbindungen | höchstens 16 gleichzeitig (`503`). |
| Login | **Erste Nachricht** nach dem Upgrade, innerhalb von 5 s ab Verbindungsaufbau. Gleicher Inhalt wie der UDP-Handshake (siehe unten), ohne zusätzliche Bytes. Bei Ablehnung schließt der Server mit Close-Code **1008** und Text `login refused`. Abgelehnt wird: falscher Schlüssel, Spieler-Id nicht in 1..999, leerer Name, Spieler schon online (egal über welchen Weg). Abgelehnte Logins legen keinen Spieler an. |
| Danach | Server schickt `Welcome`, `Inventory`, dann Chunks, Entities usw. Der Client sendet erst nach `Welcome`. |

## Framing

- **Eine binäre WebSocket-Nachricht = genau eine Protokollnachricht**, gleiche Bytes wie die Nutzlast über UDP. Das erste Byte ist der Nachrichtentyp.
- Textnachrichten sind verboten: Close **1003** `binary only`.
- Client-Nachrichten höchstens **4096 Bytes**: sonst Close **1009** `message too big`. Server-Nachrichten sind höchstens 1 MiB (ein komprimierter Chunk liegt weit darunter).
- Kanäle und Zustellarten aus UDP gibt es über WebSocket nicht. TCP liefert alles zuverlässig und in Reihenfolge, damit gelten die UDP-Garantien automatisch (ein Delta überholt seinen Chunk nie). `Position` und `Entities` sind über UDP „sequenced“: über WebSocket kann der Server `Entities` **weglassen**, wenn der Client nicht hinterherkommt (siehe Gegendruck). Der Client muss damit rechnen, dass Ticks fehlen.
- Fehlerhafte Nachrichten (falsche Länge, unbekannter Typ) zählen wie über UDP; nach 10 trennt der Server mit Close **1008** `disconnected`.

## Byte-Format

Alle Zahlen **Little Endian**. `int` = int32, `short` = int16, `ushort` = uint16, `long` = int64, `float` = IEEE-754 binary32.
**String:** `ushort L`, dann `L − 1` Bytes UTF-8. `L = 0` heißt leer. Längenbegrenzung in Zeichen: Name 32, Text 400, Schlüssel 64.
**Bytes mit Länge:** `ushort n`, dann `n` Bytes.
**ChunkPos:** `short x, short y, short z` (Chunk-Koordinaten, Chunk = 32³ Blöcke).

### Client an Server

| Typ | Name | Inhalt |
|---|---|---|
| – | Login (erste Nachricht) | `string key` (`unwritten-realms-slice-1`), `int player`, `string name` |
| 1 | Position | `float x, float z` (genau 8 Bytes nach dem Typ) |
| 2 | Edit | `int id, byte kind (0 abbauen, 1 setzen), int x, short y, int z, ushort block` (genau 17 Bytes) |
| 3 | Ask | `int npc, string question` |

### Server an Client

| Typ | Name | Inhalt |
|---|---|---|
| 10 | Welcome | `int player, int lastCommandId, float x, float z, long tick` |
| 11 | ChunkData | `ChunkPos`, Bytes mit Länge: Brotli-komprimiert, entpackt 32 768 × `ushort` Block-Ids (65 536 Bytes, Little Endian), Index `x + 32·(z + 32·y)` mit lokalen Koordinaten |
| 12 | ChunkUnload | `ChunkPos` |
| 13 | BlockDelta | `long tick, ushort n`, n × (`int x, short y, int z, ushort block`) |
| 14 | Ack | `int id, byte flags (1 angewendet, 2 Duplikat, 4 abgelaufen, 8 ungültig), byte error` |
| 15 | Entities | `long tick, byte nPlayers`, n × (`int id, float x, float z`), `ushort nNpcs`, n × (`int id, short x, short z`) |
| 16 | Names | `ushort n`, n × (`int id, byte job, string name`) |
| 17 | Inventory | `ushort n`, n × (`ushort block, int count`) |
| 18 | Answer | `int npc, string text` |

`error` im Ack: 0 keiner, 1 unbekannter Akteur, 2 außerhalb der Welt, 3 nicht abbaubar, 4 nicht setzbar, 5 außer Reichweite, 6 nicht leer, 7 ohne Halt, 8 kein Gegenstand, 9 besetzt.

**Testvektoren:** `docs/estella/r1-vectors.json` enthält die Client-Nachrichten Byte für Byte. Der Test `WebSocketTests.Vectors_MatchTheContract_AndTheServerSpeaksTheDocumentedLayout` prüft sie gegen den C#-Code, meldet sich mit dem Login-Vektor über einen rohen WebSocket an und dekodiert jede Server-Nachricht streng nach dieser Tabelle (jede Nachricht muss genau aufgehen). R2 nutzt dieselbe Datei.

## Regeln, die der Client einhalten muss (wie `ClientSession`)

1. Befehls-Ids steigen pro Spieler. Nach `Welcome` gilt `max(eigene letzte Id, lastCommandId)` als Startpunkt.
2. Jeder `Edit` bleibt beim Client, bis sein `Ack` kommt. Nach jedem `Welcome` (Reconnect, Server-Neustart) sendet der Client alle offenen Befehle **in Reihenfolge mit denselben Ids** erneut. Der Server antwortet für schon verarbeitete Ids mit dem gespeicherten Ergebnis (Flag Duplikat), nichts wirkt doppelt.
3. **Acks und Deltas kommen erst nach dem Commit.** Ein Ack heißt: dauerhaft gespeichert.
4. Nach `Welcome` alle Chunks verwerfen: der Server streamt den Sichtbereich neu.
5. Positionen sind Vorschläge. Der Server begrenzt das Tempo (8 m/s) und lässt niemanden in Fluss oder Baum laufen.

## Gegendruck und Verbindungsabbruch

- Der Server schreibt pro Client über eine eigene Warteschlange. Liegen mehr als **256 KiB** darin, werden `Entities` für diesen Client verworfen (der nächste Tick bringt frische). Liegen mehr als **8 MiB** darin, trennt der Server mit Close **1008** `too slow`. Ein toter Client fällt so spätestens auf, wenn sein Puffer voll ist; der Server schickt 20-mal pro Sekunde `Entities`.
- Der Server schickt alle 15 s einen unaufgeforderten Pong-Rahmen als Keep-Alive (RFC 6455 erlaubt das). Clients ignorieren ihn; Browser tun das selbst.
- Schließt der Server, geht der Close-Rahmen nach den schon wartenden Nachrichten raus. Danach liest der Server noch bis zum Close des Clients (höchstens 2 s) und verwirft den Rest, damit der Client den Grund sicher bekommt.
- Ein Client, der die Verbindung verliert, verbindet sich neu, meldet sich mit demselben Login an und verhält sich nach Regel 2.

## Brotli-Strategie

Die Chunk-Daten bleiben **genau gleich** wie über UDP (Brotli, Qualität 4, Fenster 22). Es gibt bewusst keinen zweiten Codec am WebSocket-Zugang und keine WebSocket-Kompression darüber. Für R2 heißt das: Der TypeScript-Client braucht einen Brotli-**Decoder**. Dass der Browser Brotli über `DecompressionStream` kann, wird nicht vorausgesetzt. R2 wählt eine JS- oder WASM-Bibliothek mit freier Lizenz (D-003) und prüft sie gegen echte Chunks aus dem Test oben. Ist das in Estella nicht machbar, wäre die Alternative ein eigener Nachrichtentyp mit anderem Codec nur für WebSocket; das wäre eine Protokolländerung und vorher in #31 anzukündigen.

## Messung

`World.Server netbench` misst die Umlaufzeit `Ask` → `Answer` (Antwort im selben Server-Tick, ohne Commit) abwechselnd über UDP und WebSocket. Cloud-VM, Loopback, Release-Build, je 300 Fragen:

| Aufbau | UDP p50 / p95 / p99 | WebSocket p50 / p95 / p99 |
|---|---|---|
| Server im selben Prozess, Tick jede Millisekunde (`netbench 300`) | 12,0 / 27,6 / 29,3 ms | 3,5 / 4,6 / 6,9 ms |
| Echter Server mit 20 Hz (`serve --ws=7802`, dann `netbench 127.0.0.1 7801 7802 100`) | 57,4 / 64,8 / 73,7 ms | 43,4 / 50,1 / 51,7 ms |

Einordnung: Auf Loopback ist WebSocket nicht langsamer. Die höheren UDP-Werte kommen sehr wahrscheinlich vom internen Sende-Takt von LiteNetLib, nicht vom Netz; das ist hier nicht weiter untersucht, weil der UDP-Weg unverändert bleiben soll. Bei 20 Hz dominiert das Warten auf den nächsten Tick.

**Offen:** Echtes LAN und WLAN, und vor allem **Head-of-Line-Blocking bei Paketverlust**. Über TCP hält ein verlorenes Paket alles dahinter auf, auch `Entities`. In diesem Container gibt es keine Möglichkeit, Verlust einzuspielen (`tc` fehlt). Messung auf echter Hardware: Server auf einem PC mit `serve world.db 7777 --ws=7778 --ws-bind=0.0.0.0`, auf einem zweiten Gerät im WLAN `netbench <server-ip> 7777 7778 300`. Bei Bedarf Verlust mit einem Werkzeug wie `clumsy` (Windows) einspielen und p99 beider Wege vergleichen.

## Tests

`tests/World.Tests/WebSocketTests.cs`, 15 Tests, plus alle 30 bisherigen (UDP-Regression):

- UDP- und WebSocket-Spieler in einer Welt: beide sehen den vollen Sichtbereich, gegenseitige Edits, Acks, konsistente Chunks.
- Kein Ack und kein Delta über WebSocket, solange der Commit scheitert.
- Reconnect mit offenen Befehlen ohne doppelte Wirkung; zweiter Login desselben Spielers über UDP und über WebSocket abgelehnt.
- Server-Absturz und Neustart auf denselben Ports: bestätigte Edits sind da, der WebSocket-Client verbindet neu, Ids laufen weiter.
- Upgrade: falscher Pfad, fremder Origin, falsche Methode, fehlender Schlüssel, zu großer Kopf; localhost-Origins erlaubt; `Sec-WebSocket-Accept` mit dem Beispiel aus RFC 6455.
- Falsche Logins (Schlüssel, NPC-Id, Zusatzbytes, Müll): Close 1008, kein Spieler gespeichert.
- Text, zu große Nachricht, kaputte Nachrichten: nur dieser Client fliegt, der UDP-Spieler spielt weiter.
- Stille Verbindung ohne Login wird nach der Frist geschlossen.
- Ein Client, der nicht mehr liest, wird bei vollem Puffer getrennt, der Server tickt weiter.
- Testvektoren und strenges Dekodieren echter Server-Nachrichten.

Ergebnis: 45 von 45 grün in 30 von 31 Läufen (Debug und Release gemischt). Auf dem Weg dahin zwei echte Ursachen für wackelnde Tests:
- **Close-Grund ging verloren:** Der Server schloss mit ungelesenen Daten, TCP antwortete mit Reset, und der Client verlor manchmal den Close-Grund. Behoben im Server: nach dem eigenen Close liest er bis zum Close des Clients weiter.
- **Thread-Pool in den Tests ausgehungert:** Die Tests blockieren beim Ticken je einen Thread, WebSocket-I/O läuft auf dem Thread-Pool. Unter paralleler Last kamen Socket-Ereignisse zu spät und die tick-begrenzten Wartezeiten liefen ab (im Release-Build bei fast jedem Lauf ein Test). Behoben im Test-Fixture mit einem höheren Thread-Pool-Minimum; danach 10 von 10 Läufen grün. Der Server selbst blockiert keinen Pool-Thread (eigene Tick-Schleife), deshalb betrifft das nur die Tests.
- **Schon vorher vorhanden:** Der alte UDP-Test `NetworkTests.Reconnect_ResendsUnacked_WithoutDoubleEffect` schlug in 31 Läufen einmal fehl. Auf der unveränderten Basis `claude/slice-server` gab es ebenfalls einen Fehlschlag in 30 Läufen, das ist also kein Effekt von R1. Nicht weiter untersucht.

**Nicht geprüft:** Estella-Client (R2), Browser, TLS (`wss://`), echtes LAN/WLAN, Windows-Lauf (macht die CI).
