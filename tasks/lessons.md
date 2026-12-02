# Lessons

| Fehler | Gegenregel | Verhindert künftig |
|---|---|---|
| Crashtest meldete einen Fehler, weil der Kill vor dem Setup-Commit des Kindprozesses lag (kein Persistenzfehler) | Im Testharness jeden Zustand, den der Kindprozess erreichen kann, gleich behandeln wie das Kind selbst | Falsche Alarme in Crashtests |
| Umweg-Messung startete beim ersten abgebauten Block, die Brücke war da noch passierbar | Messungen am fachlichen Ereignis festmachen (Brücke unpassierbar), nicht am ersten technischen Signal | Scheinbar bestandene oder scheinbar gescheiterte Gates |
| Zwei Säger starteten gleichzeitig, weil laufende Arbeit nicht im Bedarf zählte | Abgeleiteter Bedarf muss begonnene Arbeit abziehen | Überproduktion und Ressourcenschwund |
| Test-Bots liefen mit d = 0 in eine Division durch null, sendeten NaN und wurden als kaputte Peers getrennt | Bewegungscode immer auf Distanz 0 prüfen; der Server-Schutz hat korrekt gegriffen | Scheinbar instabile Netzwerk-Tests |
| Nach Server-Neustart verband sich der Client auf den alten, zufälligen Port | Neustarts in Tests auf demselben Port, wie ein echter Server | Falsch negative Neustart-Tests |
| Dialog-Test fragte an der alten Position des Fischers, der inzwischen weitergelaufen war | Tests gegen bewegte Ziele folgen dem aktuellen Zustand statt einer Momentaufnahme | Flackernde Tests |
| Close-Grund (1009) kam beim Client manchmal nicht an, weil der Server die Verbindung mit ungelesenen Daten schloss und TCP mit Reset antwortete | Nach einem eigenen Close bis zum Close der Gegenseite weiterlesen (mit Frist) und den Rest verwerfen | Verlorene Fehlergründe und wackelnde Tests bei Verbindungsabbau |
| Erwarteten `Sec-WebSocket-Accept`-Wert aus dem Gedächtnis in den Test geschrieben, er war falsch | Referenzwerte aus Spezifikationen nachrechnen statt erinnern | Falsch rote Tests und Zweifel am richtigen Code |
| WebSocket-Tests wackelten unter paralleler Last (Release fast jeder Lauf), weil blockierende Tests den Thread-Pool aushungerten, auf dem die Socket-I/O läuft | Bei async I/O in Tests mit blockierenden Schleifen das Thread-Pool-Minimum anheben; Hypothese durch Wiederholung vorher/nachher belegen | Scheinbar kaputte Netzwerk-Logik, die eigentlich ein Test-Umgebungsproblem ist |
