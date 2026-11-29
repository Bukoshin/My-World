# Vertical Slice „Das Tal“: Spielkern (headless)

Erster Baustein von Phase 2 (`docs/ROADMAP.md`): der engine-freie Spielkern, der das Gate-Szenario ohne Grafik und ohne Netzwerk vollständig durchspielt. Netzwerk (S3), Godot-Client (S1) und LLM-Dialog (S5) docken in eigenen PRs an genau diese Schnittstellen an.

Gebaut auf den Steam-Frame-Budgets (D-012), ohne dass S0 schon gemessen ist. Der Kern hat keine Engine- und keine Paketabhängigkeit, damit er auf x86-64 und ARM64 gleich läuft.

## Aufbau

| Projekt | Inhalt |
|---|---|
| `src/World.Core` | Voxel-Tal (1 × 1 km, 64 m hoch, Chunks 32³ werden erst bei Zugriff erzeugt), Bauregeln, Befehle mit Idempotenz-Journal (aus S2), Inventare, Ereignisse mit stabiler ID, NPC-Datensätze, Dorfverhalten, Fallback-Dialog, Zustands-Hash |
| `src/World.Persistence` | SQLite-Speicher (Design und Crash-Erkenntnisse aus S2): eine Transaktion pro Commit, exklusiver Schreiber, Acks erst nach Commit |
| `src/World.Server` | Konsole: `gate` (Szenario mit Protokoll), `crashtest N` (echte Prozess-Kills), `paths` (Umweg-Messung). Netzwerk-Server folgt |
| `tests/World.Tests` | 23 xUnit-Tests für Gate, Spielregeln und Persistenz |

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
