# Spike S2: Persistenz

**Frage:** Bleiben Änderungen nach einem harten Absturz konsistent, ohne verlorene oder doppelte Gegenstände? Wie schnell ist Speichern, und wie viel Platz brauchen geänderte Chunks?

## Ansatz

- **Eine SQLite-Datei für alles** (WAL-Modus): Weltdaten (Seed, Generator-Version, Tick), geänderte Chunks (Brotli-komprimiert) und Inventare.
- **Ein Commit pro Tick in einer Transaktion.** „Block abgebaut“ und „Gegenstand im Inventar“ landen damit immer gemeinsam oder gar nicht. Ein Absturz kann höchstens den letzten, noch nicht gespeicherten Tick verlieren, nie eine halbe Änderung.
- **Unveränderte Chunks werden nie gespeichert**, sondern aus dem Seed neu erzeugt. Die Generator-Version wird pro Welt geprüft.
- **Idempotente Befehle:** Jeder Spielerbefehl hat eine pro Spieler steigende ID. ID und Ergebnis werden in derselben Transaktion gespeichert wie die Wirkung. Ein nach Verbindungsabbruch oder Neustart erneut gesendeter Befehl liefert das gespeicherte Ergebnis und ändert nichts. Bestätigungen (ACK) gehen erst nach dem Commit raus.
- **Fehler beim Speichern:** Wirft der Commit, wird die Transaktion zurückgerollt. Der Spielzustand bleibt „schmutzig“, kein ACK wird freigegeben, und derselbe Speicher kann sofort erneut committen.
- **Ein Schreiber:** Der Host hält für seine Laufzeit eine exklusive Sperre auf der Datei. Ein zweiter Server oder ein Werkzeug auf derselben Datei scheitert beim Öffnen. Laden liest alle Tabellen in einem Lese-Snapshot.

**Abweichung von D-008:** D-008 schlug SQLite plus getrennte Region-Dateien für Chunks vor. Zwei getrennte Speicher brauchen eine eigene Absicherung, damit beide nach einem Absturz zusammenpassen. Die Negativkontrolle unten zeigt genau diesen Fehler. Ein einziger SQLite-Speicher löst das ohne Zusatzmechanik. Region-Dateien lohnen sich erst, wenn Messungen zeigen, dass SQLite bei großen Welten zu langsam wird. Vorschlag: D-008 durch eine Folgeentscheidung ersetzen.

## Ergebnisse (Cloud-Container, 4 vCPU x86-64, Linux, .NET 8, nicht Zielhardware)

**Absturztest** (`S2 crashtest 100`): Ein Worker-Prozess lässt 4 Spieler zufällig Blöcke abbauen und setzen (als Befehle mit ID), speichert jeden Tick und meldet danach „ack <tick>“. Er wird nach 50–600 ms mit SIGKILL beendet, ohne jedes Aufräumen. Danach werden geprüft: `PRAGMA integrity_check`, die Bilanz (pro Blocktyp muss „Blöcke in der Welt + Gegenstände in Inventaren“ gleich bleiben) und ob jeder bestätigte Tick gespeichert ist. Die Testdatenbank liegt immer in einem frisch erzeugten Temp-Verzeichnis; es wird nie ein übergebener Pfad gelöscht.

| Lauf | Abbrüche | Fehler | davon bestätigt, aber verloren | Gespeicherte Ticks |
|---|---|---|---|---|
| Ein Commit pro Tick | 100 | **0** | 0 | 7.389 |
| Negativkontrolle 1: Chunks und Inventare in zwei Commits (`--negative-control`) | 30 | **25** | 0 | 1.481 |
| Negativkontrolle 2: ACK vor dem Commit (nur zum Test eingebaut, nicht im Code) | 30 | **28** | 28 | 1.821 |

Beide Negativkontrollen zeigen, dass der Test empfindlich genug ist: Getrennt gespeicherte Welt und Inventare verlieren nachweislich Gegenstände, und ein ACK vor dem Commit bestätigt nachweislich Ticks, die dann fehlen.

**Unit-Tests** (8): u. a. echter SQL-Fehler mitten im Commit (CHECK-Verletzung) mit Rollback und erfolgreichem zweiten Commit auf derselben Verbindung, Wiederholung von Befehlen nach Neustart (bestätigte werden nicht doppelt angewendet, unbestätigte genau einmal), zweiter Schreiber wird abgewiesen (ohne exklusive Sperre schlägt der Test fehl).

**Speicher-Benchmark** (`S2 bench`):

| Messgröße | synchronous=NORMAL | synchronous=FULL |
|---|---|---|
| Commit pro Tick (bis 12 Aktionen, 4 Spieler) | p50 2,25 ms, p95 3,59 ms, max 16,2 ms | p50 1,78 ms, p95 2,63 ms, max 22,9 ms |
| Commit mit allen nicht leeren Chunks des Testgebiets (36) geändert | 4,8 ms | 5,1 ms |
| Größe eines geänderten Chunks | Ø 2,1 KB (unkomprimiert 64 KB) | gleich |
| Datei nach 2.000 Ticks | 4,1 MB inkl. WAL | gleich |

NORMAL und FULL sind im Container gleich schnell. Das heißt nur, dass `fsync` hier billig ist, nicht, dass FULL auf echter Hardware nichts kostet. Auf dem Server-PC und der Steam Frame erneut messen.

Hochrechnung, ungemessen: Pro geändertem Chunk 2 KB heißt 1 GB für etwa 500.000 geänderte Chunks, also etwa 16 km² Gelände, das bis 128 m Tiefe vollständig umgegraben wurde. Das Speicherwachstum wächst mit der Zahl der geänderten Chunks, nicht mit der Zahl der Änderungen.

## Nicht geprüft

- **Stromausfall:** Es gibt kein Versprechen für Stromausfall. `synchronous=NORMAL` schützt bei einem Prozessabsturz, bei einem Stromausfall können die letzten bestätigten Transaktionen fehlen. `FULL` (`Durability.Full`) soll das verhindern, wenn Platte und Treiber Flushes einhalten. Das lässt sich im Container nicht testen.
- Speicherwachstum über echte Spielstunden, große Welten, Zielhardware.
- NPC-Daten, Gebäude, Wirtschaft: kommen mit späteren Spikes in dieselbe Datenbank.

## Änderungen nach Review (ChatGPT, PR #6)

1. Commit-Transaktion mit `using`, Rollback bei jeder Exception, Dirty-Flags und ACKs erst nach Erfolg. Test mit echtem SQL-Fehler und Retry auf derselben Verbindung.
2. Befehls-ID und Ergebnis werden mit der Wirkung committet, ACK erst nach Commit. Replay-Test nach Neustart, im Absturztest geprüft (Negativkontrolle 2).
3. Absturztest und Benchmark nutzen nur frisch erzeugte Temp-Verzeichnisse.
4. NORMAL und FULL gemessen, kein Stromausfallversprechen.
5. Exklusive Sperre für einen Schreiber, Laden in einem Lese-Snapshot.

## Ausführen

```
dotnet build -c Release S2
dotnet S2/bin/Release/net8.0/S2.dll crashtest 100
dotnet S2/bin/Release/net8.0/S2.dll crashtest 30 --negative-control
dotnet S2/bin/Release/net8.0/S2.dll bench
dotnet test WorldStore.Tests
```
