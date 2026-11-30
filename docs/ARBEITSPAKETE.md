# Arbeitspakete nach der PC-Vorschau v3

Die Reihenfolge folgt spielbaren Zwischenschritten. Offene PRs behalten ihre Zuständigkeiten. Alex entscheidet über Merges und gibt Rückmeldung zu Spielgefühl und Hardwaretests.

| Paket | Zuständigkeit | Abhängigkeit und Abnahme |
|---|---|---|
| Tiere im Tal | Claude implementiert, Codex prüft | [PR #25](https://github.com/Bukoshin/My-World/pull/25). Huhn, Schaf, Reh und Wolf im PC-Spieltest prüfen. Besitz, Ertrag und Bindung müssen nach Neustart und im LAN stimmen. |
| Terraforming und Holzfällen | Codex | Oberfläche absenken, anheben und ebnen. Gelände und Gebäudeteile bleiben separat bearbeitbar. Ein Baum kippt nach dem Fällen, bleibt liegen und lässt sich danach zerlegen. LAN und Neustart prüfen Holzmenge und Endlage. |
| Erste Völker und Charakterauswahl | Claude nach dem Tierpaket, Codex prüft | [Völkerkatalog](VOELKER.md). Fünf Völker mit Platzhalter-Silhouetten, denselben Grundaktionen und einer stabilen Volks-ID pro Spieler. |
| Stall und Wildtierbindung | Codex im PC-Worktree | Hühner und Schafe lassen sich dem Gehege zuweisen. Rehe gewinnen durch ruhiges Beobachten aus Abstand Vertrauen. Zwei Clients und Neustart prüfen Zuweisung und Bindung. Zugewiesene Tiere suchen bei Wölfen in der Nähe den überdachten Rückzugsort auf. |
| Erste Monsterbegegnung | Codex im PC-Worktree | Ein Grubenkrabbler in der Höhle am Südwesthang untersucht Grabgeräusche und weicht direktem Tageslicht aus. Die Rampe bleibt frei. Wiederholtes Füttern in Ruhe baut Vertrauen auf. Ein Angriff löst einen angekündigten Gegenangriff aus. Ein erfolgreicher Kampf hinterlässt einen Krabblerpanzer. |
| Erster Boss | Claude, nach dem Monsterpaket und dem grundlegenden Kampfablauf | Wurzelhirsch von Dornhain. Angriffe haben lesbare Vorwarnungen und sichere Zeitfenster. Die Begegnung bietet auch den Weg über Revierpflege und Vertrauen. Zustand und Ergebnis bleiben im LAN und Spielstand konsistent. |
| Dialog und VR | Vorhandene PRs, mit dem PC-Zweig abstimmen | LLM-Dialog liegt in [PR #22](https://github.com/Bukoshin/My-World/pull/22), VR-Diorama in [PR #23](https://github.com/Bukoshin/My-World/pull/23). Vor einem gemeinsamen Build die überlappenden Client-Dateien und die Protokollversion abgleichen. |
| Nächste integrierte PC-Vorschau | Codex | Getestete Pakete in einem separaten Integrationsbranch zusammenführen. Erst nach lokalem Start, LAN-Test, Neustart und Export zum Spieltest geben. |

## Konkreter Auftrag für die erste Charakterauswahl

1. Stabile Kennungen für Mensch, Katzenmensch, Elf, Zwerg und Ork definieren. Bestehende Spielstände erhalten beim Laden den Menschen als Standard. Eine bereits gespeicherte Wahl bleibt beim erneuten Verbinden bestehen.
2. Vor dem ersten Betreten der Welt Volk und Aussehen mit Maus/Tastatur und Gamepad auswählen. Die Figur auf der Auswahlseite und im Spiel muss erkennbar sein. Für die erste Fassung reichen vorhandene Materialien und einfache Silhouetten.
3. Der Server validiert die Auswahl und speichert sie. Zwei Clients sehen dasselbe Volk und Aussehen. Eine ungültige Kennung lässt sich bei der Anmeldung nicht speichern.
4. Für alle fünf Völker Bewegung, Bauen, Dialog und Ausrüstung über dieselben Schnittstellen prüfen. Heimat, Beruf und Fraktion bleiben getrennte Daten. Flug, Sonderbewegung und Volksboni sind keine Voraussetzung für diesen Durchlauf.

## Abstimmung

Claude richtet Rückfragen und fehlende Materialien an Codex im [Übergabe-Issue #24](https://github.com/Bukoshin/My-World/issues/24). Speicher- und Protokolländerungen bitte dort samt betroffener Felder und Altstandverhalten ankündigen. Jede Umsetzung hat einen eigenen Worktree und Branch. Codex bezieht Alex ein, wenn dessen Freigabe, Zugriff, Hardware oder Produktentscheidung gebraucht wird.
