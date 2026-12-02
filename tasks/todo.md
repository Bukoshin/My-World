# My-World – Phase 0

- [x] Repository und Schreibrechte identifiziert
- [ ] Gemeinsame Arbeitsregeln AGENTS.md / CLAUDE.md
- [ ] Konsolidiertes GDD v1.0 inklusive Controller und Steam Frame
- [ ] Technische Architektur und offene Entscheidungen
- [ ] Roadmap, MVP und messbare Abnahmekriterien
- [ ] HANDOVER.md und lessons.md
- [ ] Dokumentation prüfen und Review durchführen

Keine Implementierung oder Benchmarks bisher bestätigt. Hauptbranch initialisieren, danach separate Feature-Branches und Pull Requests verwenden.

# Phase 2 – Vertical Slice „Das Tal“

Begonnen vor dem S0-Gate auf Wunsch von Alex (2026-11-29), gebaut auf den Steam-Frame-Budgets. Reihenfolge so gewählt, dass jeder PR für sich prüfbar ist und nichts mit ChatGPTs Arbeit überlappt.

- [x] Headless-Spielkern: Tal, Bauregeln, Befehle, Persistenz, Dorf, Gate-Schritte 1–5 und 7, Fallback für 6 (`src/README.md`)
- [x] Dedicated Server: LiteNetLib-Protokoll aus S3 auf `GameWorld`, Chunk-Versand, Bewegung, Acks nach Commit, 2–4 Spieler im LAN
- [x] Godot-Client: 2,5D-Kamera, Gamepad, Meshing aus S1, Blöcke abbauen/setzen, NPCs interpoliert (Sichtprüfung am PC offen)
- [ ] LLM-Dialog: S5 an die Ereignis-IDs anbinden (Vertrag S4/S5 aus `docs/INTEGRATION_CONTRACTS.md`)
- [ ] VR-Diorama (braucht S6/Steam Frame)
- [ ] Gate-Abnahme mit 2–4 echten Spielern

## Review Spielkern

20 Tests grün, Gegenprobe (Pfad nicht gespeichert) lässt die Neustart-Tests scheitern, echte SIGKILL-Abbrüche ohne Abweichung. Offen: Wegfindung kostet beim Flussumweg ~39.000 Knoten, Budget in Knoten pro Schritt gedeckelt; hierarchische Wegfindung kommt in Phase 5.

## Review Dedicated Server

27 Tests grün, Netzwerk-Tests 8× wiederholt ohne Fehler, Gegenprobe (Veröffentlichen trotz gescheitertem Commit) erkannt. LAN-Messung mit 4 Bots: Tick p99 5,5 ms, 26 kbit/s pro Spieler. Offen: echte Konten, Messung auf echtem LAN mit Steam Frame.

## Review Godot-Client

Kompiliert gegen Godot.NET.Sdk 4.7.2. Rauchtest mit echtem Godot 4.7.2 headless gegen den Server und im lokalen Host bestanden (98 Chunks gemesht, Edit bestätigt). Offen: Sichtprüfung, Spielgefühl und FPS am PC, Gamepad-Hardware, Steam Frame.

## Unabhängiges Review PR #12 (ChatGPT)

- [x] PR-Diff und Projektvorgaben geprüft
- [x] Lokale Tests, Gate und Prozessabbruchtest ausgeführt
- [x] Befunde und Ergebnisse im [Reviewprotokoll](../docs/reviews/pr-12.md) dokumentiert

## Korrekturen aus Review PR #12 (ChatGPT)

- [x] Befehlsjournal und Zustands-Hash angepasst
- [x] Brückenreparatur und Prozessabbruchtest korrigiert
- [x] 23 xUnit-Tests und beide Windows-Startvarianten geprüft (55 Prozessabbrüche).

## PC-Vorschau „Das Tal“ (ChatGPT)

- [x] Spielkern-Fixes in separatem Branch mit Dedicated Server und Godot-Client zusammengeführt
- [x] 35 xUnit-Tests und Export-Rauchtests für lokalen Host, Dedicated Server und zweiten Client bestanden
- [x] Startbare Windows-Vorschau mit LAN-Anleitung als ZIP erstellt

## PC-Vorschau v2

- [x] Mausrad auf einzelne Zoomschritte umgestellt. Trigger bleiben stufenlos.
- [x] Abbau unter der eigenen Figur freigegeben und auf V sowie den rechten Stick gelegt.
- [x] 36 xUnit-Tests bestanden. Exportierte EXE bestätigte den Abbau am lokalen Host und verarbeitete simulierte Radimpulse in beide Richtungen.

## Spieltest-Feedback zur nächsten PC-Vorschau

- [x] Bodenbearbeitung an Valheim angelehnt. Oberfläche gezielt absenken, anheben und ebnen. Erde, Sand und Geröll als Gelände behandeln. Tiefe Gruben und Tunnel bleiben über eine eigene Grabaktion möglich (von Alex bestätigt).
- [x] Stützpflicht für tiefe Gruben und Tunnel umgesetzt. Stützen sichern Decken und Wände, unzureichend gestützte Bereiche können einstürzen. Der Server berechnet die Folgen von Aushub und entfernten Stützen, damit alle Clients denselben Zustand sehen und Einstürze im Spielstand erhalten bleiben.
- [x] Automatisierte Abnahme für den Tiefbau (40 xUnit-Tests bestanden): Eine ungestützte Öffnung stürzt ein, derselbe Aushub bleibt mit wirksamen Stützen sicher. Das Entfernen einer tragenden Stütze kann einen Einsturz auslösen. Im LAN und nach Neustart stimmen Gelände und verbleibende Stützen überein.
- [ ] Bäume beim Fällen sichtbar und physisch kippen lassen. Der Baum löst sich am Stammfuß und kommt auf dem Gelände als liegender Stamm zum Stillstand. Der Stamm kann danach zu Holz weiterverarbeitet werden. Spieler und NPC-Holzfäller sollen denselben Ablauf nutzen.
- [ ] Im PC-Spieltest die Geländewerkzeuge und einen Baumfall am Hang prüfen. Im LAN denselben gefällten Baum auf beiden Clients und nach Neustart prüfen.

## Kreaturen und Aufgabenverteilung

- [x] Katalog für Nutztiere, Wildtiere, Monster und Bosse in [docs/KREATUREN.md](../docs/KREATUREN.md).
- [ ] Claude: erster spielbarer Kreaturenumfang mit Huhn, Schaf, Reh und Wolf in PR #25 zur Prüfung. [Übergabe](../docs/HANDOVER-KREATUREN.md).
- [ ] Codex: Terrain und PC-Vorschau im eigenen Worktree weiterführen.

## Spielbare Völker

- [x] 16 Völker entworfen und in [docs/VOELKER.md](../docs/VOELKER.md) festgehalten.
- [x] Erste Charakterauswahl mit Menschen, Katzenmenschen, Elfen, Zwergen und Orks in [docs/ARBEITSPAKETE.md](../docs/ARBEITSPAKETE.md) vorbereitet.
- [ ] Claude: erste Charakterauswahl (Volk und Aussehen, Server prüft und speichert, Platzhalterfiguren) im Branch `claude/slice-character-selection` zur Prüfung. Ausrüstung gibt es noch nicht; geprüft ist stattdessen das Inventar.

## Regionale Vielfalt

- [x] Völkerkatalog auf 28 Entwürfe erweitert. Die ersten fünf bleiben der Umfang der ersten Charakterauswahl.
- [x] [Tierwelt nach Biomen](../docs/BIOME-TIERE.md) mit 48 weiteren Tieren und Varianten für sechs Lebensräume recherchiert.
- [ ] Nach dem Tal-Start jeweils eine kleine Nahrungskette für Wüste und Taiga als Regionalprototyp prüfen.

## Oberflächenwerkzeuge

- [x] Absenken, Anheben und Ebnen serverseitig mit Edit- und Inventarregeln umgesetzt.
- [x] Werkzeugwechsel und Höhenprobe mit Maus/Tastatur und Gamepad angebunden.
- [x] 43 xUnit-Tests einschließlich Ressourcenbilanz, Bauwerksschutz und LAN-Persistenz bestanden. Windows-v4-Export und Start-Rauchtest erfolgreich.

## Hauptansicht für die PC-Vorschau

- [x] Alex hat Ego als Hauptansicht festgelegt. 2,5D bleibt eine umschaltbare Ansicht.
- [x] Ego-Kamera und 2,5D-Umschaltung im exportierten Windows-Build geprüft. Der Rauchtest bestätigt Augenhöhe, simulierte Mausdrehung, Zoom in beiden Modi und eine bestätigte Blockänderung.
- [ ] Sichtprüfung der Ego-Ansicht und Test mit physischem Gamepad.

## Gemeinsame Windows-Vorschau v6

- [x] Tier- und Höhenkorrekturen aus PR #25 und Charakterauswahl aus PR #27 lokal auf die Terrain- und Ego-Vorschau übernommen.
- [x] 65 xUnit-Tests unter .NET 8 bestanden. Der exportierte Godot-Rauchtest wählte per simulierten Gamepad-Aktionen Elf und Aussehen 4, zeigte vier Tiere, bestätigte eine Blockänderung und prüfte Kamera und Zoom.
- [ ] Gemeinsamer Spieltest mit physischem Gamepad und mehreren PCs.

## Baumfäll-Vorschau v7

- [x] Spieler und NPCs fällen am Stammfuß. Persistierte liegende Segmente liefern das Holz erst beim Zerlegen.
- [x] 67 Tests bestanden. Geprüft sind blockierte Fallrichtungen ohne Welt- oder Inventaränderung, Holzertrag beim Zerlegen ohne doppelte Vergabe, identische LAN-Fallhinweise nach erfolgreichem Commit und Persistenz.
- [ ] Sicht- und Spieltest am PC, besonders fallende Bäume am Hang und neben Hindernissen.

## Baumfäll-Vorschau v8

- [x] Tatsächliche Landefelder nach Commit übertragen und in der Fallanimation als Endpositionen verwenden.
- [x] 67 Tests bestanden. Der LAN-Test gleicht die übermittelten Landefelder beider Clients mit dem Serverzustand ab. Windows-x64-Export und Start-Rauchtest bestanden.
- [ ] Sichtprüfung der Animation am Hang im gerenderten Spiel.

## Flächenwerkzeuge und ein PC-Einstieg

- [x] Bodenbearbeitung als standardmäßiges Flächenwerkzeug. Gezielter Einzelblockabbau bleibt im Baumodus.
- [x] 68 xUnit-Tests einschließlich Flächenwirkung, geschützten Nachbarzellen, Materialbilanz und LAN-Persistenz bestanden.
- [x] Einen festen Paketnamen und die Regeln zur Archivierung in [PC-BUILDS.md](../docs/PC-BUILDS.md) dokumentiert.

## Geländeoberfläche

- [x] Freie Höhenübergänge über einen Block visuell geglättet. Gemeinsame Eckpunkte verhindern Spalten an Chunkgrenzen, auch nach Änderungen.
- [x] 70 xUnit-Tests bestanden. Meshing-Tests prüfen gemeinsame Hangkanten und erhaltene Kanten bei Bauwerken und Schnittebene.
- [ ] Grafischer Spieltest, insbesondere das Gefühl beim Laufen an abgerundeten Kanten.

## Dorfstart und Orientierung

- [x] Einzelspieler startet bei jedem lokalen Host-Start im Dorf. Inventar und Welt bleiben erhalten, LAN-Gäste behalten ihre Position.
- [x] Drei Startergebäude und Kompass ergänzt. Ältere Welten erhalten Gebäude einmalig an unberührten Standorten.
- [x] 73 Tests bestanden, darunter Dorfgebäude, Schutz bearbeiteter Grundstücke und Startposition nach Laden des Spielstands.

## Tierhaltung im Dorf

- [x] Umzäuntes Gehege mit Nordzugang westlich der Dorfmitte. Bestehende Weltänderungen werden bei der Platzierung berücksichtigt.
- [x] Eigene Hühner und Schafe folgen auf Befehl und können dem Gehege zugewiesen werden. Ein intakter Zaun schützt das Vieh vor Wölfen.
- [x] 75 .NET-Tests bestanden. Neue Tests prüfen die Route durch das Tor, den Besitzschutz, die Synchronisierung zwischen zwei UDP-Clients, den Neustart mit SQLite und den Schutzverlust bei Zaunschäden.
- [ ] Grafischer Spieltest mit Gamepad und LAN auf zwei PCs.
- [x] Überdachter Unterstand im Gehege. Zugewiesene Tiere weichen bei einem Wolf in der Nähe darunter aus. Abgebaute Dachblöcke werden beim Laden nicht ersetzt.
- [x] 79 .NET-Tests bestanden, darunter der Weg unter das Dach und der Schutz eines bereits bearbeiteten Standorts beim Laden eines älteren Geheges.

## Vertrauen bei Rehen

- [x] Rehe gewöhnen sich an einen Spieler, der in 5–7 Metern Entfernung stehen bleibt. Nahes Herangehen und Wölfe lösen weiterhin Flucht aus. Volles Vertrauen gilt dem jeweiligen Spieler und bleibt nach dem Neustart erhalten.
- [x] Im ersten Testlauf brachen Rehe die Flucht zu früh ab. Die Beobachtungsphase beginnt jetzt erst, wenn das Reh sich beruhigt hat.
- [x] 77 .NET-Tests bestanden. Die neuen Tests prüfen übereinstimmendes Vertrauen bei zwei UDP-Clients, Fortsetzung nach SQLite-Neustart und ausbleibenden Fortschritt für getrennte Spieler.
- [ ] Grafischer Spieltest zur Verständlichkeit des Abstandshinweises.

## Höhle am Südwesthang

- [x] Eine offene, drei Meter breite Rampe führt acht Höhenstufen in die Kammer. Die Höhle wird einmalig angelegt. Beim Laden älterer Spielstände bleiben bearbeitete Eingänge und belegte Flächen erhalten.
- [x] Die Tests prüfen Einstieg, Abstieg, Kammer und Aufstieg auf drei Welt-Seeds. Der erste Testlauf zeigte zwei Fehler in den Testannahmen. Die Kammerdecke darf natürliches Erdreich enthalten und der Altstand-Test braucht gespeicherte Welt-Metadaten.
- [x] 83 .NET-Tests, Windows-Export und Starttest bestanden.
- [x] Grubenkrabbler reagiert auf den Abbau von Erdreich und Stein und meidet direktes Tageslicht. Zwei LAN-Clients sehen ihn auf derselben Höhe in der Kammer. Nach einem Neustart bleibt genau ein Exemplar erhalten.
- [x] 85 .NET-Tests bestanden. Beim ersten Windows-Export führte eine versehentlich auf NPC-Beschriftungen angewandte Änderung zu einem Kompilierfehler. Die Tiefenprüfung wurde auf die Beschriftung des Krabblers begrenzt.
- [x] Vertrauensaufbau beim Grubenkrabbler. G/Y bietet in der Kammer ein Ei an, wenn das Tier ruhig und im Dunkeln ist. Zwischen Angeboten liegen zehn Sekunden. Der erste fütternde Spieler baut die Bindung auf. Das Befehlsjournal verhindert doppelten Verbrauch bei Wiederholung, der Spielstand erhält den Fortschritt.
- [x] 86 .NET-Tests bestanden. Der neue Test prüft Höhe, fehlendes Futter, Unruhe, Pause, Wiederholung, konkurrierende Angebote und den Neustart mit SQLite.
- [x] Kampf beim Grubenkrabbler. Er kündigt Gegenangriffe an und bleibt danach kurz offen für Treffer. Gesundheit erholt sich nach dem Rückzug. Der Sieg vergibt einmalig einen Krabblerpanzer. Füttern und Bindung bleiben möglich.
- [x] 97 .NET-Tests und der Windows-Starttest bestanden. Geprüft sind Vorwarnung, Ausweichen, Trefferschaden, Gegenangriff und einmalige Beute.

## Wolfsbindung

- [x] Wölfe gewöhnen sich bei 6–8 Metern Abstand an ruhige Spieler. Vor zu dichtem Annähern fliehen sie weiterhin.
- [x] Bei voller Bindung folgt der Wolf auf H/LB+Y und jagt keine Nutztiere mehr. Der Server speichert Bindung und Führstatus über die vorhandenen Tierfelder.
- [x] 87 .NET-Tests bestanden. Der neue Test prüft Vertrauensaufbau, Folgen, Warten und den Schutz von Nutztieren.

## Lebende Siedlungen und Wildbestände

- [x] Wilde Rehe und Wölfe bekommen Nachwuchs, wenn zwei erwachsene Tiere derselben Art nahe genug beieinander sind. Nachwuchs muss heranwachsen. Bei zu kleinem oder erloschenem Bestand gibt es keinen Ersatz aus dem Nichts.
- [x] Die Jagd entnimmt einzelne Tiere aus dem gespeicherten Bestand. Felle gibt es pro Tier einmal. Gebundene Tiere sind geschützt.
- [x] 89 .NET-Tests und der Windows-Starttest bestanden. Die Wildtier-Tests prüfen Nachwuchs, Reifegrenze, einmalige Fellausgabe und dauerhafte Ausrottung nach SQLite-Neustart.
- [x] Dorfbewohner merken sich Begegnungen, bilden Haushalte und ziehen gemeinsam in ein neues Familienhaus. Geburten verbrauchen Nahrung aus der Feldarbeit. Kinder wachsen heran und werden als kleinere Figuren dargestellt. Beziehungen, Geburtszeit und Wohnort werden gespeichert.
- [x] Neue Haushalte lösen Wohnungsbau westlich des Dorfs aus. Der Bau überspringt belegte oder bearbeitete Flächen. Einwohner, Haushalte, Familienhäuser und Nahrung sind im HUD sichtbar.
- [x] 91 .NET-Tests und Windows-Starttest bestanden. Neue Tests prüfen das natürliche Wachstum des Startdorfs, den Schutz bearbeiteter Bauflächen sowie Haushalt und Geburt nach SQLite-Neustart.
- [x] Ausbau zu Siedlung und Stadt. Einwohnerzahl und Familienhäuser lösen Kornspeicher und Rathaus aus. Der Speicher verdoppelt den Nahrungsvorrat. Die Ortsstufe im HUD hängt auch von den gebauten Einrichtungen ab.
- [x] Langzeittest zeigte, dass Geburten die ursprünglich für öffentliche Bauten vorgesehene Vorratsschwelle blockierten. Öffentliche Bauten richten sich jetzt nach Einwohnern und Wohnraum; Nahrung bleibt eine Voraussetzung für Geburten. Fehlende Namespace-Importe beim ersten Build wurden korrigiert.
- [x] 92 .NET-Tests und der Windows-Starttest bestanden. Geprüft sind natürlicher Ausbau bis zur Stadt, Gebäudeanforderungen, Verlust der Speicherkapazität bei Schäden und Wiederladen der Stadt.
- [x] Hungrige wilde Wölfe greifen aus dem vorhandenen Bestand das Vorratslager an. Der Alarm erscheint im HUD. Spieler und eingesetzte Wachen können den Angriff abwehren. Das Rudel muss einen begehbaren Weg finden und kann bereits vor dem Lager gejagt werden. Angriff, Ergebnis und Zeitpunkt werden gespeichert.
- [x] 96 .NET-Tests und Windows-Starttest bestanden. Geprüft sind der Weg eines vorhandenen Rudels über die Brücke, Vorratsverlust, Abwehr durch Spieler und Wache, Neustart während des Angriffs und ausbleibende Angriffe nach Ausrottung.
- [x] Die Siedlung baut einen Wachposten am Lager auf einer freien Fläche. Bei Alarm vertreiben Wachen einzelne Wölfe, wenn sie Sicht auf sie haben. Der intakte Posten vergrößert die Reichweite und erlaubt eine zusätzliche Wache. Vertriebenen Wölfen bleibt ihr Platz im Wildbestand. Der erste Test zeigte, dass die anfänglichen Bauplätze mit Aufenthaltsorten der Dorfbewohner kollidierten. Die Bauplätze liegen jetzt östlich des Lagers abseits der Hauptstraße.
- [x] 97 .NET-Tests und Windows-Starttest bestanden. Der Verteidigungstest prüft den gebauten Wachposten, die zusätzliche Wache und den Rückzug beider Wölfe ohne Vorratsverlust.

## Wurzelhirsch von Dornhain

- [x] Boss mit angekündigtem Stampfer, Ausweichfenster und stärkerem Stampfer nach den ersten Treffern.
- [x] Zwei wiederbegrünte Äsungsplätze ermöglichen ein Abkommen. Beide Auflösungen vergeben einmalig ein Wurzelherz und bleiben im Spielstand erhalten. Der erste Test zeigte, dass das Anlegen des ersten Platzes den zweiten im selben Chunk blockierte. Die Prüfung verwendet jetzt den Stand vor dem Anlegen beider Plätze.
- [x] 99 .NET-Tests und der Windows-Starttest bestanden. Geprüft sind Ausweichen, Sieg, die Begrünung über Spielbefehle und die Persistenz beider Ergebnisse.
- [ ] Grafischer Spieltest der Bossvorwarnungen und der Sichtbarkeit der Äsungsplätze.

## Weltenauswahl

- [x] Lokaler Start bietet drei Spielplätze zur Auswahl. Platz 1 verwendet den bisherigen Spielstand und das bestehende Profil. Plätze 2 und 3 speichern Welt und Charakterauswahl separat. Der Direktstart akzeptiert `--local --world-slot=N` und lehnt ungültige Plätze ab. Beim ersten Export wurde ein Namenskonflikt zwischen Godot und dem .NET-Dateizugriff erkannt. Die Auswahl verwendet jetzt ausdrücklich Godots Dateizugriff.
- [x] 99 .NET-Tests bestanden. Die Windows-Rauchtests bestätigten, dass die Auswahl beim Öffnen keine Welt anlegt, Platz 2 eine eigene Weltdatei verwendet und Platz 1 bytegenau erhalten bleibt.

## Ziele im Tal

- [x] F4/LB+Start öffnet eine Übersicht über Brücke, Grubenkrabbler, Wurzelhirsch und Ortsausbau. Anzeigen werden aus den tatsächlichen Blöcken, Kreaturen und der Ortsstufe abgeleitet. Frühere Siege werden anhand ihrer einmaligen Beute erkannt. Neue Siege erhalten einen eindeutigen Spielstandsmarker.
- [x] 100 .NET-Tests und der Windows-Starttest bestanden. Zwei LAN-Clients zeigen übereinstimmend Schäden und Begegnungsergebnisse. Der Weltstand bleibt nach SQLite-Neustart erhalten.

## Handwerk

- [x] Spieler verarbeiten einen Stamm zu vier Brettern und zwei Laubblöcke zu einem Strohdachblock. Beide Rezepte verwenden dieselbe Inventarlogik wie NPCs und laufen über das Serverjournal. Tastatur und Gamepad haben direkte Eingaben.
- [x] 101 .NET-Tests bestanden. Der LAN-Test prüft Rezepte, fehlendes Material, ungültige Ausgaben, einmalige Ausführung bei Wiederholung und Speicherung nach Neustart.
- Der erste Startversuch vor Abschluss der Exportdateien meldete einen .NET-Hostfehler. Nach Fertigstellung des Exports lief der Windows-Starttest erfolgreich.
- [x] Schafwolle kann zu einem Verband verarbeitet werden. Verbände stellen bis zu 35 Gesundheit wieder her. Bei voller Gesundheit, Benommenheit oder während der kurzen Wartezeit bleibt der Verband erhalten.
- [x] 102 .NET-Tests bestanden. Der neue LAN-Test prüft Heilung, Materialverbrauch, Wiederholungsschutz und Persistenz von Gesundheit und Inventar.

## Erste Ausrüstung

- [x] Ein Lederwams lässt sich aus zwei Rehfellen oder einem Wolfspelz herstellen. Rehfelle haben Vorrang. Das angelegte Wams reduziert Treffer von Grubenkrabbler und Wurzelhirsch um 10. Der Ausrüstungszustand bleibt gespeichert.
- [x] 103 .NET-Tests bestanden. Der LAN-Test prüft beide Rezepte, den Vorrang von Rehfellen, Anlegen, einmalige Ausführung, Schadensminderung und Neustart.

## LAN-Einstieg

- [x] Gäste können im Startmenü eine Host-Adresse und eine Spieler-ID eingeben. Das Menü prüft die Adresse vor dem Verbinden; die Kommandozeile nutzt dieselbe Prüfung. F5/RB+Start verbindet nach einem Abbruch erneut.
- [x] 116 .NET-Tests bestanden. Im Windows-Zweiprozess-Test trat der Gast dem Host bei und erhielt Welt und Figuren. Der reguläre Abbau-Rauchtest ist für diesen Aufbau nicht geeignet, da der Host auf dem Zielblock steht. Der Abbau wird separat im lokalen Einzelspieler-Rauchtest geprüft.

## Nachwuchs im Dorfgehege

- [x] Zwei erwachsene Tiere derselben Art und desselben Besitzers bekommen im intakten Gehege Nachwuchs. Der Bestand ist auf acht Hühner und sechs Schafe im Gehege begrenzt. Jungtiere übernehmen die Gehegezuweisung, sehen kleiner aus und liefern erst später Ertrag.
- Der erste Gesamtlauf zeigte eine zu frühe Prüfung in einem bestehenden LAN-Test. Dieser wartet jetzt auf die Aktualisierung von Inventar und Besitz, bevor er beide Clients vergleicht.
- [x] 117 .NET-Tests und Windows-Starttest bestanden. Zwei LAN-Clients sehen dasselbe Jungtier. Besitz, Alter und Ertragsbeginn bleiben nach Neustart konsistent.


## Windows-Export und Codex-Freigaben

- Der Godot-.NET-Export im eingeschränkten Codex-Modus meldete „.NET: Assemblies not found“ und brach ab. Die Datei `GodotSharp/Api/Debug/GodotSharp.dll` war in der installierten Engine vorhanden. Der bestehende Windows-Build bleibt auf dem zuletzt erfolgreich geprüften Stand.

- Der Code verhindert Geburten auf unbetretbaren Feldern. Alle 118 .NET-Tests bestanden, einschließlich Zaunschäden, unbetretbarem Boden und Begrenzung der Nachzucht. Für diesen Prüflauf wurde kein Godot-Export gestartet.


## Bewegung im Tal

- [x] Springen, Knien und Rutschen mit Tastatur und Gamepad. Der Sprung ist an der Deckenhöhe begrenzt. Rutschen bremst und stoppt an einem Hindernis. Die Ego-Kamera folgt der Haltung.
- [x] Sprunghöhe und Körperhaltung werden an andere LAN-Clients übertragen. Geländestufen folgen weiterhin der bestehenden Bewegungskollision.
- [x] 118 .NET-Tests und Windows-Rauchtest bestanden. Der Windows-Test löst Springen, Knien und Rutschen aus und prüft ihre Wirkung.
- [x] 119 .NET-Tests und Windows-Bewegungstest bestanden. Der UDP-Test prüft die sichtbare Haltung, Begrenzung der Sprunghöhe und unveränderte serverseitige Standhöhe.
- [x] Kniend oder rutschend können Spieler einen Block hohe Durchgänge passieren. Unter einer niedrigen Decke bleibt die Figur unten. Der Server prüft dieselbe Durchgangshöhe wie der Client.
- [x] 120 .NET-Tests und Windows-Bewegungstest bestanden. Der LAN-Test prüft den niedrigen Durchgang, blockiertes Aufstehen und die Rückkehr ins Freie.

## Feldhasen, Wildschweine und Traditionen

- [x] Zwei neue Wildtierarten mit lokalen Beständen, Nachwuchs und Jagd. Wildschweine kündigen nach einem Treffer einen Gegenangriff an. Die Charakterauswahl zeigt Traditionen und Herkunftsregionen für alle fünf spielbaren Völker. 121 .NET-Tests und der Windows-Starttest sind bestanden.

## Völker im Dorf und Jagdhandwerk

- [x] Alle fünf spielbaren Völker sind unter den Dorfbewohnern vertreten. Gespräche über Tradition, Kultur oder Herkunft geben Einblick in ihre Gemeinschaften. Kinder erhalten die Zugehörigkeit eines Elternteils. Wildschweinhaut und Hasenfelle können zum Lederwams verarbeitet werden.
- [x] 124 .NET-Tests und der Windows-Starttest sind bestanden. Zwei LAN-Clients sehen dieselbe Volkszugehörigkeit. Beide neuen Lederwams-Rezepte wurden geprüft.

## Auftrag zum Brückentag

- [x] Der Fischer erklärt den Auftrag. Spieler können ihm vier Bretter für das Dorflager abgeben und erhalten einmalig einen Verband. 125 .NET-Tests und Windows-Starttest bestanden. Ein UDP-Test prüft Dialog, Reichweite, einmalige Inventaränderungen und den Neustart.

## Furtstation und Talgestaltung

- [x] Furtstation am Westufer mit HUD-Wegweiser, ueberarbeitete Licht- und Wasserfarben sowie leichter Nebel. 126 .NET-Tests und Windows-Starttest bestanden. Ein Test prueft Fussweg, LAN-Synchronisation und Speicherung.

## Tiermodelle

- [x] Huhn, Schaf, Reh, Wolf, Wildschwein, Feldhase und Wurzelhirsch mit eigenen Silhouetten. Tiermodelle drehen sich in Laufrichtung. 126 .NET-Tests und Windows-Starttest bestanden. Die Sichtprüfung im Spielfenster steht aus.
- [x] Godots Exportprozess musste nach dem Zeitlimit beendet werden. Das Exportprotokoll bestätigte das fertig geschriebene Paket. Clientbibliothek, Start und ZIP-Inhalt wurden anschließend separat geprüft.

## 2,5D-Welt und Kreaturen-Sprites

- [x] Orthografische 2,5D-Startansicht mit umschaltbarer Ego-Perspektive. Gelände und Gebäude bleiben räumlich. Alle acht Tier- und Monsterarten nutzen gezeichnete, zur Kamera ausgerichtete Sprites.
- [x] Godot-Import, Windows-Export und Starttest bestanden. Der Test prüft Standardansicht, Zoom und Ansichtswechsel sowie die Sprite-Ressourcen im Export. Sichtprüfung im Spielfenster steht aus.

- [x] Spielfigur, Mitspieler, Dorfbewohner und Charakterauswahl auf 2D-Zeichnungen umgestellt. Der Windows-Starttest prüft Spielfigur, Figuren im Dorf und Charakterauswahl. Der erste Export wurde vor Abschluss des .NET-Kopiervorgangs beendet und scheiterte beim Start. Der vollständige Wiederholungsexport bestand den Test. Sichtprüfung steht aus.

- [x] Spielfiguren, Dorfbewohner, Tiere und Monster haben Zeichnungen für Vorder-, Seiten- und Rückenansicht. Die Seite wird für links und rechts gespiegelt. Die sichtbare Ansicht folgt Bewegungsrichtung und Kamera. Windows-Starttest prüft die Richtungswahl und lädt alle Ansichten für Kreaturen sowie die Ansichten für alle spielbaren Völker. Sichtprüfung im Spielfenster steht aus.

- [x] Gras, Boden, Holz, Bretter und Strohdächer mit eigenen Oberflächenmustern. Neu gezeichnete Figuren mit korrigierten Proportionen in allen Ansichten. Ein gerendertes Testbild zeigte zu dichten Nebel in 2,5D. Die Nebeldichte wurde daraufhin gesenkt. Der anschließende Windows-Starttest bestand.

- [x] Sichtpruefung des Windows-Builds a4aa60b am Dorfstart mit D3D12 auf Intel Iris Xe. Figurensprites und die getrennten Muster fuer Gras, Bretter und Strohdach sind bei reduziertem Nebel sichtbar. Die kurze Aufnahme lief bis zum geplanten Ende. Die Aufnahme ist keine FPS-Messung.

- [x] Wärmeres Licht, organische Grasflecken und nähere 2,5D-Kamera. Steuerungshilfe und entfernte NPC- und Tiernamen verdecken die Welt beim Start weniger. Die D3D12-Sichtprüfung in einer frischen Testwelt und der Windows-Starttest sind bestanden.

- [x] Kostenlose Godot-taugliche Grafik-Assets geprüft und in docs/GRAFIK-ASSETS.md dokumentiert. Die CC0-Holztextur von Poly Haven für Bretter und Stützen ist eingebunden. D3D12-Grafikprüfung und Windows-Starttest bestanden.

- [x] Holz-Halbblöcke und zwei Zaunrichtungen aus Brettern. Bauteile belegen je einen Voxelplatz, die Rasterlogik prüft ganze Zellen. Sprünge mit Anlauf haben eine servergeprüfte Flugbahn und Landestelle. 131 .NET-Tests und Windows-Starttest bestanden, einschließlich LAN-Tests für Gräben und tiefere Landungen.

- [x] Steuerung nach der offiziellen Minecraft-Java-Belegung für Bewegung, Abbauen und Setzen, Inventar, Schnellleiste, Menü und Perspektivwechsel. Das Tal startet im Baumodus. F2 öffnet die Geländewerkzeuge, Alt+Mausrad zoomt. Der erste Export scheiterte an zwei alten Referenzen auf die Mausfreigabe. Der korrigierte C#-Build und der Windows-Starttest mit Prüfung der Mausbelegung und Menüs waren erfolgreich.

- [x] Bauwerkstatt mit Kategorien, Symbolen, Bestand und Materialkosten. Die Platzierungsvorschau berücksichtigt Abmessungen, Reichweite, freien Rasterplatz und Stützung. Windows-Starttest prüft Öffnen, Eingabesperre und Schließen. D3D12-Aufnahme prüft das gerenderte Menü.

- [x] Bretter, Halbblöcke, Zaunriegel und Strohdach können direkt in der Bauwerkstatt hergestellt werden. Das Menü zeigt die Anzahl der angefertigten Teile und den Materialbedarf. Oberfläche und Serverausführung teilen dieselben Rezepte. 131 .NET-Tests und Windows-Starttest bestanden.

- [x] Furtstation als Vergleichsszene mit Kiesweg und fällbaren Bäumen mit gestaffelten Kronen in frisch erzeugten Welten. Spielfiguren und Dorfbewohner federn beim Laufen leicht. 131 .NET-Tests, Windows-Starttest und D3D12-Aufnahme auf Augenhöhe bestanden. Der erste Client-Export scheiterte an einer doppelten Zuweisung des Aufnahmeschalters. Die endgültige Aufnahme verwendet eine eigene Kamera und einen separaten Spielstand.

- [x] Baumkronen verwenden ein eigenes Blattmuster mit dunklen und hellen Gruppen. D3D12-Sichtprüfung an der Furt und Windows-Starttest bestanden.

- [x] Figurensprites mit Stofffalten, volksspezifischen Besatzfarben, Stiefeln und Gürteltaschen in allen Richtungsansichten. Katzenmenschen erhalten eine gezeichnete Schnauze. Windows-Starttest und D3D12-Aufnahme an der Furt bestanden.

- [x] Ego-Perspektive über F5, wieder über F3 und per Schaltfläche im Esc-Menü erreichbar. Der Windows-Starttest löst F5 und F3 als Tasteneingaben aus und prüft Projektion, Augenhöhe, Mausblick und Zoom.

- [x] Flusswasser nutzt einen animierten Shader mit ziehenden Wellen und hellen Wellenkämmen. Die Textur verwendet Weltkoordinaten, damit die Bewegung über Chunkgrenzen durchläuft. D3D12-Aufnahme an der Furt und Windows-Starttest bestanden.

- [x] Drei gezielte Baumfalltests bestanden. Für die größeren Furtbäume prüft der LAN-Test fünf passende Stammsegmente, Veröffentlichung erst nach erfolgreicher Speicherung, einmalige Holzernte und Wiederanlauf nach einem Neustart.

- [x] Ein Wolkenhimmel mit hellem Horizont und tieferem Blau in der Höhe gibt der Landschaft mehr Tiefe. D3D12-Aufnahme an der Furt und Windows-Starttest bestanden.

- [x] Die Himmelsnebelstärke wurde nach Sichtprüfung reduziert, damit Wolken und Farbverlauf am Horizont erkennbar bleiben. D3D12-Aufnahme an der Furt und Windows-Starttest bestanden.

- [x] Ein Wolkenhimmel mit hellem Horizont und tieferem Blau in der Höhe gibt der Landschaft mehr Tiefe. D3D12-Aufnahme an der Furt und Windows-Starttest bestanden.

- [x] Bauvorschau erklärt Reichweite, belegte Zellen und fehlende Stützung direkt über der Schnellleiste. Serverablehnungen werden kurz angezeigt. Windows-Starttest bestanden.

- [x] Halbblöcke und Zaunriegel lassen sich anhand ihrer sichtbaren Form anvisieren. Leere Bereiche in derselben Zelle blockieren den Zielstrahl nicht. Markierung, Platzierungsvorschau und Geometrie teilen dieselben Abmessungen. 135 .NET-Tests und Windows-Starttest bestanden.

## ECC und Papercraft

- [x] Konfiguration vor Installation gesichert und Basiseinstellungen verglichen. Lokale ECC-Auswahl mit fünf geprüften Skills in Codex und Claude Code aktiviert. Sieben Rollen je Tool konfiguriert. Pluginlisten, Claude-Agentenliste und Codex-Rollendateien geprüft. Keine ECC-Hooks und kein neuer MCP-Server.
- [x] Papercraft-Lizenz und Godot-Portierung in docs/ECC-PAPERCRAFT.md bewertet. Getrennter Godot-Prototyp unter prototypes/papercraft-ford läuft headless und rendert unter Windows.
- [ ] Papercraft-Geometrie im Hauptspiel mit bearbeitbaren Objekten und Renderleistung vergleichen.

- [x] Generatorrevision 2 und Papercraft-Oberflächen sind in der lokalen Windows-Vorschau verfügbar. Neue Welten erhalten Berge, Seen und die Südküste. Ältere Weltdateien behalten ihre Generatorrevision. 138 .NET-Tests, Windows-Starttest und Paketprüfung bestanden. Der erste Starttest des neuen Exports überschritt sein Zeitlimit. Sichtprüfung der neuen Regionen im Spiel steht aus.
