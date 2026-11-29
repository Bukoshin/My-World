# Lessons

| Fehler | Gegenregel | Verhindert künftig |
|---|---|---|
| Crashtest meldete einen Fehler, weil der Kill vor dem Setup-Commit des Kindprozesses lag (kein Persistenzfehler) | Im Testharness jeden Zustand, den der Kindprozess erreichen kann, gleich behandeln wie das Kind selbst | Falsche Alarme in Crashtests |
| Umweg-Messung startete beim ersten abgebauten Block, die Brücke war da noch passierbar | Messungen am fachlichen Ereignis festmachen (Brücke unpassierbar), nicht am ersten technischen Signal | Scheinbar bestandene oder scheinbar gescheiterte Gates |
| Zwei Säger starteten gleichzeitig, weil laufende Arbeit nicht im Bedarf zählte | Abgeleiteter Bedarf muss begonnene Arbeit abziehen | Überproduktion und Ressourcenschwund |
| Test-Bots liefen mit d = 0 in eine Division durch null, sendeten NaN und wurden als kaputte Peers getrennt | Bewegungscode immer auf Distanz 0 prüfen; der Server-Schutz hat korrekt gegriffen | Scheinbar instabile Netzwerk-Tests |
| Nach Server-Neustart verband sich der Client auf den alten, zufälligen Port | Neustarts in Tests auf demselben Port, wie ein echter Server | Falsch negative Neustart-Tests |
| Dialog-Test fragte an der alten Position des Fischers, der inzwischen weitergelaufen war | Tests gegen bewegte Ziele folgen dem aktuellen Zustand statt einer Momentaufnahme | Flackernde Tests |
| VR-Rauchtest baute einen Block ab, auf dem gerade ein NPC stand („Occupied“) | Automatische Tests im lebenden Dorf rechnen mit den Spielregeln und wählen ein anderes Ziel, statt die Regel zu umgehen | Zufällig rote Rauchtests |
| Gestenprüfung verglich mit einem Startabstand, den das Skript schon im ersten Frame verändert hatte | Skriptierte Eingaben beginnen im ersten Frame mit dem Ausgangswert (t = 0) | Messfehler, die wie Logikfehler aussehen |
