# Das Tal – Windows-PC-Vorschau

Entpacke den gesamten Ordner und starte **Das Tal.exe**. Die Vorschau ist für Windows x64. Wähle beim Start einen von drei Spielplätzen. Ein belegter Platz setzt seine Welt fort, ein freier Platz startet eine neue Welt. Die bisherige Standardwelt ist Platz 1. Sie läuft mit einem eingebauten Host und speichert unter `%APPDATA%\Unwritten Realms - Tal PC Preview\welt.db`.

Die beiden zusätzlichen Spielplätze liegen im selben Ordner und verwenden `welt-2.db` bzw. `welt-3.db`. Für den Direktstart per Kommandozeile kannst du `-- --local --world-slot=2` verwenden.

## Handwerk

**K** oder **LB halten + Steuerkreuz rechts** macht aus einem Stamm vier Bretter. **L** oder **RB halten + Steuerkreuz rechts** macht aus zwei Laubblöcken einen Strohdachblock. Beide Ergebnisse landen im Inventar und können im Baumodus gesetzt werden.

Mit **U** oder **LB halten + X** verarbeitest du Schafwolle zu einem Verband. Mit **I** oder **RB halten + X** verwendest du ihn. Ein Verband stellt bis zu 35 Gesundheit wieder her. Bei voller Gesundheit wird keiner verbraucht.

**N** oder **LB und RB halten + X** stellt ein Lederwams her. Das Spiel verwendet der Reihe nach zwei Rehfelle, eine Wildschweinhaut, drei Hasenfelle oder einen Wolfspelz. Mit **M** oder **LB und RB halten + Y** ziehst du es an oder aus. Das Wams reduziert jeden Treffer von Grubenkrabbler oder Wurzelhirsch um 10 Schaden.

## Bäume fällen

Suche einen Baum im Wald östlich vom Dorf. Ziele auf den untersten Stammblock und baue ihn mit **Linksklick / B** im Baumodus ab. Der Baum kippt, wenn er in einer der vier Richtungen Platz zum Landen hat. Zerlege danach die liegenden Stammstücke, um Holz zu erhalten. NPC-Holzfäller nutzen dieselbe Regel. Die Animation folgt den tatsächlichen Landeplätzen, auch an Hängen. Für das LAN benötigen Host und Gäste denselben aktuellen Build.

## Charakter auswählen

Beim ersten Start wählst du mit Maus, Tastatur oder Gamepad zwischen Mensch, Katzenmensch, Elf, Zwerg und Ork. Pro Volk gibt es vier Aussehensvarianten. Der Server speichert die Wahl pro Spieler-ID. Eine bekannte Spieler-ID behält ihr bisheriges Aussehen. In älteren Spielständen angelegte Spieler starten als Mensch.

## Im LAN spielen

1. Die Person, die hostet, startet **Das Tal.exe** und lässt das Spiel offen. Der Host verwendet UDP-Port 7777.
2. Die anderen wählen im Startmenü **LAN-Spiel beitreten**, geben die private LAN-Adresse des Hosts ein und wählen jeweils eine freie Spieler-ID. Alternativ geht der Direktstart aus PowerShell:

   ```powershell
   & '.\Das Tal.exe' -- --server=192.168.1.20:7777 --id=2 --name=Bea
   ```

3. Ersetzt die Beispieladresse durch die des Hosts und verwendet unterschiedliche IDs (2, 3, 4). Wenn Windows nach Netzwerkzugriff fragt, reicht der Zugriff im privaten Netzwerk. Der geschlossene Host beendet die gemeinsame Sitzung. Bei einem Verbindungsabbruch kannst du mit **F5** oder **RB halten + Start** erneut verbinden.

## Ziele und Orientierung

Mit **F4** oder **LB halten + Start** öffnest du die Übersicht. Sie zeigt den Zustand der Brücke, offene und abgeschlossene Begegnungen sowie die nächste Ortsstufe. Im LAN sehen alle denselben Weltstand.

Mit **T** kannst du Dorfbewohner nach ihrer Kultur, Herkunft oder ihren Traditionen fragen. Alle fünf spielbaren Völker sind auch im Dorf vertreten.

### Auftrag zum Brückentag

Frag den Fischer in der Nähe der Brücke nach dem **Brückentag** oder einem **Auftrag**. Gib ihm aus der Nähe mit **F6** oder **RB halten + Steuerkreuz links** vier Bretter. Sie kommen ins Dorflager und stehen für Reparaturen bereit. Dafür erhältst du einmal pro Spielstand und Spieler-ID einen Verband.

## Dorfstart und Orientierung

Im Einzelspieler startest du im Dorf, auch wenn du die Welt vorher an einem anderen Ort verlassen hast. Dein Inventar und deine Weltänderungen bleiben gespeichert. Als LAN-Gast behältst du beim Wiederverbinden deine letzte Position.

Vom Dorf folgst du dem Kompass nach Osten. Die Brücke liegt etwa 80 Meter entfernt. Der Wald beginnt ungefähr weitere 60 Meter hinter der Brücke am Ostufer. Bei einer intakten Brücke kannst du direkt dorthin laufen. Ist sie unterbrochen, liegt die Furt südlich davon.

Neue Welten haben drei begehbare Startergebäude. Ältere Welten erhalten sie einmalig auf freien, unberührten Grundstücken. Wenn du dort schon gebaut oder gegraben hast, bleibt dein Stand erhalten und das betroffene Grundstück wird übersprungen.

## Ego-Perspektive

Mit **F7** oder **LB+RB+Steuerkreuz rechts** öffnest du die Bauwerkstatt. Die Kategorien zeigen Bauteile, Materialkosten und Bestand. Für Bretter, Halbblöcke, Zaunriegel und Strohdächer kannst du das Rezept direkt in der Werkstatt ausführen. Wähle ein verfügbares Teil, danach zeigt die grüne oder rote Vorschau den geplanten Platz. **Rechtsklick/A** setzt das Teil. **Esc** schließt die Werkstatt.

Mit **B** sägst du aus einem Brett zwei Holz-Halbblöcke (0,5 × 0,5 × 0,5 m). **O/P** fertigt stattdessen zwei Zaunriegel für Ost–West oder Nord–Süd. Mit **1–9**, **Mausrad** oder **R** wechselst du zum Bauteil. Jedes Bauteil belegt einen Rasterplatz.

Halte eine Laufrichtung und drücke **Leertaste** (Gamepad **LB+A**), um über einen schmalen Graben oder von einer erhöhten Fläche zu springen. Der Sprung braucht eine freie Flugbahn und einen festen Landeplatz in Reichweite. Im Stand hüpfst du auf der Stelle.

Die Vorschau startet in der 2,5D-Übersicht. Gelände und Gebäude sind räumlich. Spielfiguren, Dorfbewohner, Tiere und Monster erscheinen als 2D-Sprites mit Vorder-, Seiten- und Rückenansicht. Die Ansicht folgt der Laufrichtung und dem Kamerawinkel. Mit **Alt+Mausrad** zoomst du, mit **Pfeil links/rechts** oder **LB/RB** drehst du die Übersicht. **F5**, **F3** oder **Back** wechselt in die Ego-Ansicht und zurück. Im Esc-Menü erreichst du dieselbe Funktion über **Perspektive wechseln**. Dort steuerst du den Blick mit **Maus** oder **rechtem Stick** und zielst mit dem Fadenkreuz. **Esc** öffnet das Spielmenü und **E** das Inventar. Mit **F8** kannst du eine getrennte LAN-Verbindung erneut aufbauen.

## Springen, knien und rutschen

**Leertaste / LB halten + A** springt. **Shift** hält dich in der Schleichhaltung. **Strg** lässt dich sprinten. Am Gamepad schaltet **LB+B** die Schleichhaltung um. **Z / LB und RB halten + B** lässt dich beim Laufen kurz in Laufrichtung rutschen. Hindernisse stoppen das Rutschen. In der Ego-Ansicht bewegt sich die Kamera mit. Mitspieler sehen deine Sprunghöhe und Körperhaltung im LAN. Kniend oder rutschend passt du durch einen Block hohe Durchgänge. Unter einer niedrigen Decke bleibst du automatisch unten. Die bisherigen Grenzen für Geländestufen gelten weiter.

## Oberfläche formen

Die Vorschau startet im **Baumodus**. Mit **F2** oder einem Druck auf den linken Stick wechselst du zum Flächenwerkzeug **Absenken**. Linksklick oder B auf Erde, Gras, Sand oder Kies bearbeitet die anvisierte Spalte und bis zu vier angrenzende Spalten. Beim Absenken bleiben tiefere Nachbarfelder stehen, beim Anheben bleiben höhere Nachbarfelder stehen. Das Material bewegt sich zwischen Gelände und Inventar.

- **F2 / linken Stick drücken** wechselt zwischen Absenken, Anheben, Ebnen und Bauen. **Linksklick / A** wendet das gewählte Werkzeug an.
- **Ebnen** arbeitet pro Anwendung bis zu eine Schicht in Richtung Zielhöhe. **Linksklick / B** übernimmt die Höhe der anvisierten Oberfläche.
- Im Modus **Bauen und Einzelblockabbau** kannst du einzelne Bauteile setzen und abbauen. **V / rechten Stick drücken** gräbt gezielt unter der Figur. Fels, Wasser und Bauwerke lassen sich mit den Flächenwerkzeugen nicht verändern.

Bei freiem Gelände werden Übergänge von einer Höhenstufe als schräge Flächen dargestellt. Steile Kanten, Bauwerke und die Schnittebene im Tiefbau behalten ihre klaren Kanten. Reichweite, Material, Kollision und Spielstände folgen weiterhin dem Voxelraster.

## Furtstation am Südufer

Folge dem Westufer nach Süden. Kurz vor der Furt steht ein begehbarer Unterstand mit Strohdach. Kompass und Zielübersicht zeigen dir die Koordinaten und Entfernung. In älteren Welten wird die Station auf einem freien Bauplatz ergänzt.

## Höhle am Südwesthang

Vom Dorfspawn liegt der Eingang rund 32 Meter westlich und 52 Meter südlich. Eine offene, drei Meter breite Rampe führt über Stufen in die Felskammer. Über denselben Weg kommst du zurück. Die Höhle wird in älteren Spielständen einmalig angelegt, wenn der Bereich frei ist.

In der Kammer lebt ein Grubenkrabbler. Baust du im Baumodus in seiner Nähe Erdreich oder Stein ab, läuft er in Richtung der Erschütterung. Fällt durch einen geöffneten Schacht Tageslicht auf ihn, sucht er einen dunkleren Platz. Wenn er ruht, kannst du ihm aus der Nähe mit **G / Y** ein Hühnerei anbieten. Vier Eier mit jeweils zehn Sekunden Pause bauen volles Vertrauen auf. Das HUD zeigt den Fortschritt.

Du kannst die Begegnung auch als Kampf spielen. **J / RB halten + Y** greift in unmittelbarer Nähe an. Wenn der Krabbler ausholt, weiche etwa zwei Meter zur Seite aus. Greife im Erholungsfenster erneut an. Nach vier Treffern bleibt ein Krabblerpanzer zurück. Im Rückzug erholst du dich von Treffern.

## Tiefe Gruben und Tunnel

Grabe mit Linksklick oder B stufenweise in einen Hang. Mit C oder Steuerkreuz links blendest du das Gelände oberhalb der Schnittebene aus. Bild auf/ab beziehungsweise Steuerkreuz hoch/runter verschieben die Ebene. Mit V oder dem rechten Stick gräbst du unter deinen Füßen.

Für eine Stütze brauchst du einen Stamm im Inventar. Wähle **Stütze** mit R oder Steuerkreuz rechts und setze sie mit Linksklick oder A auf tragfähigen Boden neben den geplanten Gang. Stützen lassen sich stapeln. Eine Stütze neben dem Gang sichert das benachbarte Feld, wenn sie auf Höhe der unteren oder oberen Gangzelle steht. Sichere den nächsten Abschnitt, bevor du tiefer gräbst.

Ab drei Blöcken unter dem ursprünglichen Gelände kann loses Material lokal aus Decke oder Wand in einen ungestützten Gang oder eine Grube rutschen. Beim Entfernen einer Stütze wird die Umgebung neu geprüft. Baut eine Rampe mit Stufen von höchstens einem Block, damit ihr wieder herauskommt.

Für den LAN-Beitritt brauchen Host und Gäste dieselbe Version. Bestehende Spielstände können weiterverwendet werden.

## Was ihr ausprobieren könnt

- WASD oder linker Stick zum Laufen. Linksklick oder B baut ab, Rechtsklick oder A setzt einen Block. Mit dem Mausrad wählst du einen Block. Alt+Mausrad oder die Trigger zoomen. Mit V oder einem Druck auf den rechten Stick baust du direkt unter deiner Figur ab. F1 oder Start öffnet die Hilfe.
- Die Brücke liegt etwa 80 m östlich vom Dorf. Baut die Bretter mittig über die ganze Breite ab. Beobachtet, wie das Dorf reagiert und die Brücke mit selbst beschafftem Holz repariert.
- In der Nähe des Fischers öffnet T das Fragefeld. X auf dem Gamepad fragt „Was ist passiert?“. Die Vorschau antwortet aus gespeicherten NPC-Erinnerungen mit vorgefertigten Antworten.
- Nach der Reparatur das Spiel schließen und erneut öffnen, um den gespeicherten Zustand zu sehen.

Dies ist eine PC-Vorschau. Sichtprüfung, Gamepad-Spielgefühl und eine Partie auf mehreren PCs stehen als Spieltests aus.

## Wie das Dorf wächst

Dorfbewohner können nach wiederholten Begegnungen eine Familie bilden. Familien brauchen Wohnraum und einen Nahrungsvorrat, bevor ein Kind geboren werden kann. Bauern füllen den Vorrat. Neue Familienhäuser entstehen westlich vom Dorf, sofern ein freier Bauplatz verfügbar ist. Kinder haben kleinere Figuren und wachsen heran. Im HUD stehen Ortsstufe, Einwohner, Familien, Familienhäuser und Nahrungsvorrat.

Bei mindestens 28 Einwohnern, vier Familienhäusern entsteht nördlich des Dorfs ein Kornspeicher. Damit wird der Ort zur Siedlung und kann 120 statt 60 Nahrung lagern. Ab 40 Einwohnern und zehn Familienhäusern wird ein Rathaus gebaut. Mit beiden Gebäuden gilt der Ort als Stadt. Fehlende Dachblöcke an der tragenden Ecke können ersetzt werden.

## Wolfsangriffe

Wenn mehrere wilde Wölfe hungrig sind, können sie gemeinsam zum Vorratslager an der Ostseite des Dorfs ziehen. Der Alarm erscheint im HUD. Du kannst das Lager bewachen oder die Wölfe mit der Jagdaktion aufhalten. Mit der Siedlung entstehen Wachdienste und ein Wachposten. Wachen treiben einzelne Wölfe auf Sicht zurück. Ein intakter Wachposten erhöht die Reichweite und ermöglicht eine zusätzliche Wache. Hindernisse beeinflussen den Weg der Wölfe. Erreichen sie das unbewachte Lager, verlieren die Bewohner Nahrung.

## Wurzelhirsch von Dornhain

Am östlichen Rand des Waldes findest du den Wurzelhirsch. Mit **J / RB halten + Y** greifst du ihn aus der Nähe an. Weiche dem angekündigten Stampfer aus und kontere im Erholungsfenster. Nach mehreren Treffern deckt sein Stampfer eine größere Fläche ab.

Für ein Abkommen stellst du die beiden kahlen Äsungsplätze je zwei Schritte südwestlich und südöstlich vom Hirsch mit Grasblöcken wieder her. Sprich ihn danach mit **G / Y** an. Ein Sieg oder ein Abkommen bringt einmalig ein Wurzelherz. Die Entscheidung bleibt im Spielstand erhalten.

## Jagd und Wildbestände

Mit **J** oder **RB halten + Y** jagst du ein wildes Reh oder einen Wolf in unmittelbarer Nähe. Nach mehreren Treffern erhältst du ein Fell. Tiere, die einem Spieler vertrauen, sind vor der Jagd geschützt. Zwei erwachsene Wildtiere derselben Art müssen in derselben Gegend leben, damit Nachwuchs möglich ist. Ein vollständig verschwundener Bestand wird auch nach einem Neustart nicht neu erzeugt.

- Feldhasen halten sich auf den offenen Wiesen südlich der Weide auf und fliehen vor Spielern. Wildschweine leben am südlichen Waldrand. Nach einem Treffer kündigen sie einen Gegenangriff an. Beide Bestände können sich vermehren oder durch Jagd erlöschen.

## Tierhaltung im Dorf

Das umzäunte Gehege liegt im Südwesten des Dorfs. Der Eingang ist auf der Nordseite. Bei einem Wolf in der Nähe weichen zugewiesene Hühner und Schafe unter das Strohdach aus. Bretter und Dachblöcke lassen sich abbauen. In bestehenden Welten kommt der Unterstand nur auf eine freie Fläche im intakten Gehege.

- Geh zu einem Huhn am Hof. **G** oder **Y** am Gamepad interagiert mit dem nächsten Tier. Nimm ein herrenloses Huhn an und sammle später Eier.
- Suche die Schafe auf der Weide am Ostufer. Nimm ein Schaf an, sammle Wolle und schau, wie es auf Wölfe aus dem Wald reagiert.
- Drücke bei deinem Tier **H** oder halte **LB** und drücke **Y**, damit es dir folgt. Führe es durch den Eingang und gib denselben Befehl im Gehege erneut, sobald ihr beide darin seid. Der Status „im Gehege“ bleibt im Spielstand gespeichert.
- Sind zwei erwachsene Hühner oder Schafe desselben Spielers dem intakten Gehege zugewiesen, können sie Nachwuchs bekommen. Jungtiere bleiben im Gehege und liefern erst als erwachsene Tiere Eier oder Wolle. Im Gehege ist Platz für bis zu acht Hühner und sechs Schafe.
- Ein intakter Zaun schützt die Tiere im Gehege vor Wölfen. Abgebaute Zaunbretter kannst du durch Bretter an derselben Stelle ersetzen. Bei älteren Welten wird das Gehege auf einer freien Fläche ergänzt.
- - Halte bei einem ruhigen Wolf 6–8 Meter Abstand und bleib stehen. Nach vier ruhigen Abschnitten von je zehn Sekunden vertraut er dir. Mit **H / LB+Y** kannst du ihn dir folgen oder warten lassen. Ein Wolf mit vollem Vertrauen jagt keine Nutztiere mehr.
- Halte am Waldrand etwa 5–7 Meter Abstand zu einem Reh und bleib stehen. Nach jeweils zehn ruhigen Sekunden wächst sein Vertrauen. Bei vollem Vertrauen lässt es dich auch näher heran. Zu dichtes Herangehen oder ein Wolf in der Nähe lässt das Reh fliehen.
- Wenn ihr im LAN testet, prüft gemeinsam, wem das Tier gehört und ob beide dieselben Änderungen beim Einsammeln und Führen sehen.

## An der Furtstation

Frisch erzeugte Welten haben an der südlichen Furtstation einen Kiesweg und eine Baumgruppe mit gestaffelten Kronen. Der Weg beginnt westlich der Hütte. Bestehende Furtstationen behalten ihren bisherigen Zustand.
