# Spike S2: Persistenz

**Frage:** Bleiben Änderungen nach einem harten Absturz konsistent, ohne verlorene oder doppelte Gegenstände? Wie schnell ist Speichern, und wie viel Platz brauchen geänderte Chunks?

## Ansatz

- **Eine SQLite-Datei für alles** (WAL-Modus): Weltdaten (Seed, Generator-Version, Tick), geänderte Chunks (Brotli-komprimiert) und Inventare.
- **Ein Commit pro Tick in einer Transaktion.** „Block abgebaut“ und „Gegenstand im Inventar“ landen damit immer gemeinsam oder gar nicht. Ein Absturz kann höchstens den letzten, noch nicht gespeicherten Tick verlieren, nie eine halbe Änderung.
- **Unveränderte Chunks werden nie gespeichert**, sondern aus dem Seed neu erzeugt. Die Generator-Version wird pro Welt geprüft.

**Abweichung von D-008:** D-008 schlug SQLite plus getrennte Region-Dateien für Chunks vor. Zwei getrennte Speicher brauchen eine eigene Absicherung, damit beide nach einem Absturz zusammenpassen. Die Negativkontrolle unten zeigt genau diesen Fehler. Ein einziger SQLite-Speicher löst das ohne Zusatzmechanik. Region-Dateien lohnen sich erst, wenn Messungen zeigen, dass SQLite bei großen Welten zu langsam wird. Vorschlag: D-008 durch eine Folgeentscheidung ersetzen.

## Ergebnisse (Cloud-Container, 4 vCPU x86-64, Linux, .NET 8, nicht Zielhardware)

**Absturztest** (`S2 crashtest <db> 100`): Ein Worker-Prozess lässt 4 Spieler zufällig Blöcke abbauen und setzen und speichert jeden Tick. Er wird nach 50–600 ms mit SIGKILL beendet, ohne jedes Aufräumen. Danach werden `PRAGMA integrity_check` und die Bilanz geprüft: Pro Blocktyp muss „Blöcke in der Welt + Gegenstände in Inventaren“ gleich bleiben.

| Lauf | Abbrüche | Fehler | Gespeicherte Ticks |
|---|---|---|---|
| Ein Commit pro Tick | 100 | **0** | 9.561 |
| Negativkontrolle: Chunks und Inventare in zwei Commits (`--negative-control`) | 30 | **25** | 1.767 |

Die Negativkontrolle beweist, dass der Test empfindlich genug ist: Werden Welt und Inventar getrennt gespeichert, gehen nach Abbrüchen nachweislich Gegenstände verloren.

**Speicher-Benchmark** (`S2 bench <db>`):

| Messgröße | Wert |
|---|---|
| Commit pro Tick (12 Aktionen, 4 Spieler) | p50 2,07 ms, p95 2,98 ms, max 24,7 ms |
| Commit mit allen nicht leeren Chunks des Testgebiets (36) geändert | 6,6 ms |
| Größe eines geänderten Chunks | Ø 2,1 KB (unkomprimiert 64 KB) |
| Datei nach 2.000 Ticks | 4,1 MB inkl. WAL |

Hochrechnung, ungemessen: Pro geändertem Chunk 2 KB heißt 1 GB für etwa 500.000 geänderte Chunks, also etwa 16 km² Gelände, das bis 128 m Tiefe vollständig umgegraben wurde. Das Speicherwachstum wächst mit der Zahl der geänderten Chunks, nicht mit der Zahl der Änderungen.

## Nicht geprüft

- **Stromausfall:** `synchronous=NORMAL` schützt bei einem Prozessabsturz, bei einem Stromausfall können die letzten Transaktionen fehlen. Das lässt sich im Container nicht testen. Für Dedicated Server ist `synchronous=FULL` eine Option, Kosten messen.
- Speicherwachstum über echte Spielstunden, große Welten, Zielhardware.
- NPC-Daten, Gebäude, Wirtschaft: kommen mit späteren Spikes in dieselbe Datenbank.

## Ausführen

```
dotnet build -c Release S2
dotnet S2/bin/Release/net8.0/S2.dll crashtest /tmp/s2.db 100
dotnet S2/bin/Release/net8.0/S2.dll crashtest /tmp/s2n.db 30 --negative-control
dotnet S2/bin/Release/net8.0/S2.dll bench /tmp/s2b.db
dotnet test WorldStore.Tests
```
