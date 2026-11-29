# Lessons

| Fehler | Gegenregel | Verhindert künftig |
|---|---|---|
| Crashtest meldete einen Fehler, weil der Kill vor dem Setup-Commit des Kindprozesses lag (kein Persistenzfehler) | Im Testharness jeden Zustand, den der Kindprozess erreichen kann, gleich behandeln wie das Kind selbst | Falsche Alarme in Crashtests |
| Umweg-Messung startete beim ersten abgebauten Block, die Brücke war da noch passierbar | Messungen am fachlichen Ereignis festmachen (Brücke unpassierbar), nicht am ersten technischen Signal | Scheinbar bestandene oder scheinbar gescheiterte Gates |
| Zwei Säger starteten gleichzeitig, weil laufende Arbeit nicht im Bedarf zählte | Abgeleiteter Bedarf muss begonnene Arbeit abziehen | Überproduktion und Ressourcenschwund |
