# Integrationsvertrag – Vertical Slice (Review-Entwurf)
Bearbeiter: ChatGPT. Keine Produktionsimplementierung, keine Merges. Geprüfte Heads: S2 742bf63, S3 c0cb741, S4 a69abd7, S5 01bfc4d.
## Plan
- [x] Offene PRs und Schnittstellen prüfen.
- [x] Integrationsrisiken und Abnahmetests definieren.
- [ ] Gemeinsame Schnittstellen implementieren nach S0-Gate und Abstimmung.
- [ ] Integrationstests ausführen und Ergebnisse dokumentieren.
## S2/S3
Ein autoritativer WorldStore statt separater Chunk-Kopien als Wahrheit. Authentifizierte stabile Spieler-ID, persistente Befehls-ID, Nutzlastbindung, Ergebnisjournal. Positive IDs, definierte Reihenfolge und Lückenbehandlung; bei abgelaufenem Journal explizit Resync statt erfundenem Erfolg. S2 Apply kann bei ID <=0 und unbekanntem Spieler auf fehlenden Dictionary-Eintrag zugreifen; vor Aufruf validieren. S3 MoveTo gewährt bei mehreren Meldungen im selben Tick jeweils neues Bewegungsbudget; pro Tick kumulativ begrenzen, serverseitiger Spawn. S3 akzeptiert selbst angegebene Spieler-ID nur im Spike. Begrenzte Eingangsqueue, Rate-Limits, Rechte/Inventar/Material/Sichtlinie prüfen. Keine Weltänderung, ACK oder Delta als bestätigt veröffentlichen vor erfolgreichem Commit; bei Fehler Retry ohne erneute Mutation oder Reload aus durablem Zustand. Auch Duplikat eines noch nicht committeten Befehls darf kein ACK vor Commit erzeugen. Client hält unbestätigte Befehle bis terminalem Ergebnis, Reconnect und Restart mit derselben ID. Versionierte Chunk-Snapshots und Deltas aus derselben Welt.
## S4/S5
S4 Memory(Tick, Kind, SubjectId, Importance) hat keine stabile Ereignis-ID; S5 MemoryFact(Id, Kind, Text, Importance) benötigt eine eindeutige persistente Zuordnung. Server erstellt begrenzten, unveränderlichen NPC-Kontext aus beobachteten Ereignissen; keine fremden privaten Erinnerungen. Zeit/Ort/Quelle/Unsicherheit erhalten, Text aus strukturierten Fakten erzeugen. FactCheck ist nur Heuristik: gleiche Schlüsselwörter können eine gegenteilige Aussage enthalten; ohne Zitate werden viele erfundene Aussagen akzeptiert. Autoritative Fakten ausschließlich strukturiert aus Serverzustand, freie Dialoge nicht als Beweis. ActionGate muss am tatsächlichen Ausführungspunkt erneut anhand aktueller NPC-/Spieler-ID, Distanz, Rechte, Ziel, Ressourcen und Zustandsversion prüfen. Keine direkte Mutation aus Modelltext. DialogService liefert erst nach vollständiger Antwort; FirstSayMs ist kein gemessener UI-/TTS-Start. Keine ungeprüfte Ausgabe als validiert streamen. Begrenzte LLM-Queue, Timeout, Fallback; Simulationsloop wartet nicht auf Modell.
## Abnahmematrix (noch nicht ausgeführt)
| ID | Szenario | Erwartung |
|---|---|---|
| I01 | Crash vor Commit, Replay | Genau eine Wirkung nach Retry |
| I02 | Crash nach Commit vor ACK, Replay | Originalergebnis, keine zweite Wirkung |
| I03 | SQL-Fehler, Duplikat im selben Tick | Kein vorzeitiges ACK/Delta; Bilanz korrekt |
| I04 | Reconnect, alte/negative/übersprungene ID, andere Nutzlast | Definierte Ablehnung oder Resync, kein Crash |
| I05 | 20 Spieler, 5% Verlust, Paketflut und Positionsspam | Begrenzte Queue, Bewegungslimit, konsistente Chunks |
| I06 | NPC Tierwechsel und Neustart | Identische persistente Ereignis-IDs und Erinnerungen |
| I07 | Fremde Erinnerung, widersprüchlicher Text, Injection | Kein autoritativer falscher Fakt oder unzulässige Mutation |
| I08 | NPC-Zustand ändert sich während LLM-Anfrage | Aktion bei Ausführung erneut prüfen, ggf. ablehnen |
| I09 | 20 gleichzeitige Dialoge, Modell aus/Timeout | Begrenzte Last, Fallback, Server tickt weiter |
| I10 | UI/TTS mit validierter Antwort | Tatsächliche Antwortlatenz messen, keine unvalidierte Ausgabe |
## Review
S3/S5-Korrekturen sind im Quellcode sichtbar; Autor meldet 10 bzw. 29 Tests. Keine unabhängige Laufzeitausführung. S2/S3 und S4/S5 sind noch nicht integriert. S0 Hardware-Gate bleibt offen. S6 kann parallel isoliert bearbeitet werden.
