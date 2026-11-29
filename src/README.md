# Vertical Slice „Das Tal“: Spielkern (headless)

Erster Baustein von Phase 2 (`docs/ROADMAP.md`): der engine-freie Spielkern, der das Gate-Szenario ohne Grafik und ohne Netzwerk vollständig durchspielt. Netzwerk (S3), Godot-Client (S1) und LLM-Dialog (S5) docken in eigenen PRs an genau diese Schnittstellen an.

Gebaut auf den Steam-Frame-Budgets (D-012), ohne dass S0 schon gemessen ist. Der Kern hat keine Engine- und keine Paketabhängigkeit, damit er auf x86-64 und ARM64 gleich läuft.

## Aufbau

| Projekt | Inhalt |
|---|---|
| `src/World.Core` | Voxel-Tal (1 × 1 km, 64 m hoch, Chunks 32³ werden erst bei Zugriff erzeugt), Bauregeln, Befehle mit Idempotenz-Journal (aus S2), Inventare, Ereignisse mit stabiler ID, NPC-Datensätze, Dorfverhalten, Fallback-Dialog, Zustands-Hash |
| `src/World.Persistence` | SQLite-Speicher (Design und Crash-Erkenntnisse aus S2): eine Transaktion pro Commit, exklusiver Schreiber, Acks erst nach Commit |
| `src/World.Ai` | NPC-Dialog mit lokalem LLM (S5): Prompt mit eingezäunten Fakten, Schema-Prüfung, FactCheck, ActionGate, begrenzte asynchrone Warteschlange |
| `src/World.Net` | Dedicated Server (D-014) und engine-freie Client-Sitzung auf LiteNetLib, Protokoll und Lehren aus S3 |
| `src/World.Server` | Konsole: `serve` (Dedicated Server, 20 Hz, optional `--llm=URL`), `llmbench N` (Dialog-Latenz gegen echten llama-server), `lan` (Server plus Bots, Messung), `gate`, `crashtest N`, `paths` |
| `tests/World.Tests` | 35 xUnit-Tests: Gate, Spielregeln, Persistenz, 7 Netzwerk-Tests über echtes UDP (Loopback), 5 für Mesher und Raycast |
| `client/` | Godot-4.7.2-Client, siehe `client/README.md` |

## Das Tal

Fluss in Nord-Süd-Richtung (Achse 520 ± 40 m, 9 m breit), Holzbrücke bei z = 500 (11 × 3 Bretter), Furt 140 m südlich, Wald (145 Bäume) und Felder am Ostufer, Dorf mit 24 NPCs am Westufer: 10 Bauern, 3 Holzfäller, 2 Säger, 2 Baumeister, 7 Dorfbewohner (einer davon ein Fischer direkt an der Brücke). Der Generator rechnet nur mit Ganzzahlen, damit jede Plattform bitgleiches Gelände erzeugt.

## Gate-Szenario und Ergebnis

`BridgeGate` spielt das Szenario deterministisch durch, alle Spielereingaben gehen über `GameWorld.Apply`.

| Schritt | Umsetzung | Nachweis (Test) |
|---|---|---|
| 1 Spieler zerstört die Brücke | Alex baut 6 Bretter über die ganze Breite ab, mit denselben Regeln wie alle (Reichweite 8 m, nicht unter eigenen oder fremden Füßen) | `Step1_…` |
| 2 NPC merkt sich den Täter | Der Fischer sieht es (24 m Wahrnehmung) und speichert eine Erinnerung mit Ereignis-ID und Täter. Wer später vorbeikommt, weiß nur „kaputt, Täter unbekannt“ | `Step2_…` |
| 3 Dorf plant Reparatur und beschafft Holz | Reparaturauftrag, sobald ein Bewohner davon weiß. Bedarf wird jeden Schritt aus dem Zustand abgeleitet: fehlende Bretter, Lagerbestand, Stämme. Holzfäller fällt einen Baum, Säger macht 4 Bretter pro Stamm, Baumeister holt sie | `Step3_…` |
| 4 Umweg | Pfade über die zerstörte Stelle werden verworfen, Bauern laufen über die Furt. Neuplanung aller betroffenen NPCs in ≤ 1 s Spielzeit | `Step4_…` |
| 5 Wiederaufbau mit Spielerregeln | Baumeister setzt alle 6 Bretter über `TryPlace` (Reichweite, Stütze, Inventar). Danach nutzen die Bauern die Brücke wieder | `Step5_…` |
| 6 Dialog | Ohne LLM: Antwort aus der gespeicherten Erinnerung („Ich habe gesehen, wie Alex die Brücke beschädigt hat. Inzwischen ist sie wieder repariert.“). Die strukturierten Fakten mit Ereignis-ID sind die Eingabe für den LLM-Prompt aus S5 | `Step6_…` |
| 7 Harter Neustart, Zustand identisch | Absturz an drei Stellen des Szenarios: geladener Zustand hat denselben SHA-256-Hash wie ein Lauf ohne Absturz und läuft danach bitgleich weiter | `Step7_…` (3 Fälle), `crashtest` |

Laufzeit des Szenarios (1600 Schritte, Release, Cloud-VM): etwa 0,85 s, langsamster Schritt 46 ms. Die Reparatur ist nach rund 1100 Schritten fertig (gut 9 Minuten Spielzeit, weil der Holzfäller über die Furt laufen muss).

Die erste Linux-Messung mit `World.Server crashtest` verwendete SIGKILL nach zufälligen Wartezeiten. Für die beiden damaligen Läufe wurden 90 Prozessabbrüche, 0 Zustandsabweichungen und 0 verlorene bestätigte Commits berichtet. Die aktuelle Prüfung ist unten beschrieben.

In der ursprünglichen Gegenprobe führte das Weglassen der NPC-Pfade zu Abweichungen in allen drei Neustart-Tests. Die Tests vergleichen den geladenen Zustand und den Weiterlauf mit der Referenz.

## Dedicated Server

Ein Prozess hostet die Welt (`World.Server serve [db] [port]`), Clients verbinden sich per UDP. Der Server arbeitet einen Tick nach dem anderen ab (20 Hz): empfangen, Befehle anwenden, alle 10 Ticks ein Simulationsschritt (0,5 s Spielzeit), Commit, erst dann veröffentlichen.

- **Nichts vor dem Commit:** Acks, Block-Deltas, Chunk-Snapshots und Inventare gehen erst raus, wenn der Commit durch ist. Scheitert er, bleibt alles zurück und der nächste Tick versucht es erneut (Vertrag S2/S3 aus #11).
- **Chunks und Deltas** teilen sich pro Chunk einen geordneten Kanal (8 Weltkanäle, aus S3), so kann ein Delta seinen Chunk nie überholen. Sichtbereich 7 × 7 Chunk-Säulen, Budget 16 Chunks pro Spieler und 48 gesamt pro Tick.
- **Bewegung** wie in S3 mit Tempolimit 8 m/s pro Tick-Anker, zusätzlich kann niemand in den Fluss oder in einen Baumstamm laufen.
- **Befehle** haben eine Id pro Spieler. Der Client hält jeden Befehl bis zum Ack und sendet nach einem Reconnect oder Server-Neustart alle offenen in derselben Reihenfolge mit denselben Ids, der Server antwortet dann mit dem gespeicherten Ergebnis.
- **Anmeldung** im Slice nur über Schlüssel, Spieler-Id und Name (LAN). Ein zweiter Login desselben Spielers wird abgelehnt. Echte Konten kommen mit Internet-Multiplayer.
- **Dialog:** `Ask` an einen NPC in höchstens 8 m Entfernung. Ohne `--llm` antwortet sofort die Vorlage, mit `--llm` das Modell über die Warteschlange (siehe unten). Jede Antwort trägt ihre Quelle (`DialogSource`), der Client markiert Vorlagen.

Netzwerk-Tests (echtes UDP über Loopback): 4 Spieler mit vollem Sichtbereich und konsistenten Chunks nach Edits, Tempolimit und Flussgrenze, kein Ack und kein Delta bei fehlgeschlagenem Commit, Reconnect ohne doppelte Wirkung, doppelter Login abgelehnt, kaputte Pakete trennen nur den Absender, Server-Absturz mit Neustart (bestätigte Edits sind da, Ids laufen weiter), und das ganze Gate-Szenario über das Netz bis zur Antwort des Fischers. 8 Wiederholungen der Netzwerk-Tests liefen ohne Fehler. Gegenprobe: veröffentlicht der Server trotz gescheitertem Commit, schlägt der Commit-Test fehl.

LAN-Messung (`lan 4 60`, 4 Bots laufen 5 m/s und bauen alle 0,5 s, Cloud-VM, Loopback): Server-Tick p50 0,62 ms, p99 5,5 ms, Maximum 28 ms bei 50 ms Budget. Commit p50 0,75 ms, Maximum 15 ms. Upload 26 kbit/s pro Spieler. Echte Netze mit Verlust hat S3 schon gemessen.

## LLM-Dialog

`World.Server serve [db] [port] --llm=http://127.0.0.1:8080` bindet einen laufenden llama-server an (Modell und Messwerte aus S5). Der Tick wartet nie auf das Modell:

1. Der Tick nimmt eine Momentaufnahme: nur die eigenen Fakten des NPCs, jede mit ihrer Ereignis-ID, dazu die Vornamen aller Bewohner und Spieler für die Namensprüfung. Fremde Erinnerungen gehen nie in den Prompt.
2. Die Warteschlange (`DialogQueue`) lässt höchstens 2 Anfragen gleichzeitig und 8 insgesamt zu. Ist sie voll oder wartet der Spieler schon auf eine Antwort, antwortet sofort die Vorlage (`Busy`). Wer länger als 2 s wartet, bekommt ebenfalls die Vorlage.
3. Gesprochener Text muss nach 1,5 s beginnen, die ganze Antwort nach 4 s fertig sein, sonst `Timeout`. Gezeigt wird nur eine vollständige Antwort, die Schema und FactCheck besteht (bekannte Ereignis-IDs, Text erwähnt die zitierten Fakten, keine fremden Zahlen oder Namen).
4. Kommt die Antwort an, prüft der Tick erneut: Haben sich die Fakten des NPCs inzwischen geändert, ist die Antwort veraltet (`Stale`) und die Vorlage antwortet aus dem aktuellen Stand.
5. Die vorgeschlagene Aktion läuft durch `ActionGate` und wird im Slice immer zu `none`. Ein Dialog ändert nie die Welt.

| Vertrag | Prüfung | Test |
| --- | --- | --- |
| I06 Ereignis-IDs über Neustart | Nach Absturz und Neustart validiert dieselbe Modellantwort mit derselben ID | `Server_AnswersFromModel_CitingStableEventIds_AcrossRestart` |
| I07 Fremde Fakten, Widerspruch, Injection | Erfundene oder fremde IDs, falsche Namen und Zahlen werden verworfen; Injection und vorgeschlagener Angriff ändern den Zustands-Hash nicht | `Validate_…`, `FactCheck_…`, `Server_InjectionAndSuggestedAttack_ChangeNothing` |
| I08 Zustand ändert sich während der Anfrage | Antwort verworfen, Vorlage aus dem aktuellen Stand | `Server_NpcLearnsSomethingDuringRequest_AnswerIsDiscarded` |
| I09 20 parallele Dialoge, Modell hängt | 8 angenommen, 12 sofort Vorlage, alle nach unter 3 s beantwortet; Server-Tick dabei unter 100 ms | `Queue_TwentyAtOnce_…`, `Server_ModelHangs_…` |
| I10 echte Latenz | Gemessen von der Frage bis zur validierten Antwort beim Client; mit Test-Modell p95 rund 540 ms. Auf der RTX 2070: `World.Server llmbench 20 --llm=URL` | `Server_MeasuresValidatedLatency` |

Offen: Messung mit echtem Modell auf der RTX 2070 (Ziel p95 unter 2 s für validierte Antworten), Sprachausgabe (TTS), Tierwechsel aus S4 (der Slice hat nur einen NPC-Tier).

## Bewusste Vereinfachungen (für spätere PRs)

- **Wegfindung:** A* über ein 384 × 384-m-Fenster um Dorf, Brücke und Furt. Ein Umweg um den Fluss kostet rund 39.000 Knoten bzw. 18 ms. Das Budget ist pro Schritt in Knoten gedeckelt (80.000), nicht in Millisekunden, damit die Simulation deterministisch bleibt. Für 24 NPCs reicht das, die hierarchische Wegfindung aus Phase 5 löst es grundsätzlich.
- **Zeit:** Ein Simulationsschritt sind 0,5 s Spielzeit (NPCs laufen 2 m/s). Der Server tickt das Netzwerk schneller, der Client interpoliert.
- **Wahrnehmung:** Radius ohne Sichtlinie. Das Dorf erfährt sofort, was ein Bewohner weiß (kein Weitererzählen).
- **Keine NPC-Ebenen:** Bei 24 NPCs laufen alle aktiv. Die Ebenen aus S4 kommen mit Phase 3/5.
- **Speicher:** Geänderte Chunks werden komplett gespeichert (Brotli), keine Paletten-Kompression. Ereignisse sind nur angehängt, nie geändert.
- **Szenario-Treiber** liegt in `World.Core/Scenarios`, weil Tests, Crashtest und später die Admin-UI ihn nutzen.

## Aktueller Prozessabbruchtest

`crashtest` wählt pro Lauf einen reproduzierbaren Checkpoint. Der Kindprozess meldet den bestätigten Commit und wartet in der nächsten offenen Transaktion. Der Elternprozess beendet ihn hart, lädt die Datenbank und prüft Integrität, Tick, SHA-256-Hash und Weiterlauf. Ein vorzeitig beendeter Kindprozess zählt als Fehler. Der Test lässt sich unter Windows als Apphost und über `dotnet World.Server.dll` starten.

## Ausführen

```
dotnet test tests/World.Tests
dotnet run --project src/World.Server -c Release -- gate
dotnet run --project src/World.Server -c Release -- crashtest 50
```
