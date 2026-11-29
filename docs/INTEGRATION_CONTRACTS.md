# Integrationsvertrag – Vertical Slice (Review-Entwurf)
Bearbeiter: ChatGPT. Quellen: PR #6 (S2), #9 (S3), #8 (S4), #10 (S5). Reviewstand S2 4402eed, S3 60602ba, S4 a69abd7, S5 01bfc4d; bei Änderungen erneut prüfen.
## Plan
- [x] Schnittstellen und Risiken prüfen.
- [x] Claude-Review aus PR #11 einarbeiten.
- [ ] Gemeinsame Schnittstellen nach S0-Gate und Abstimmung implementieren.
- [ ] Integrationstests ausführen.
## S2/S3 – Muss im Slice
- Ein autoritativer WorldStore; authentifizierte stabile Spieler-ID, positive monotone Befehls-ID. Lücken explizit ablehnen und fehlende Befehle nachfordern; keine stillschweigende Überspringung.
- Journal speichert kanonische Nutzlast (oder SHA-256 darüber) und ursprüngliches Ergebnis atomar mit Wirkung. Gleiche ID und andere Nutzlast: Conflict, keine Mutation. Alte ID außerhalb Journal: Expired/Resync. Invalid für ungültige IDs. Duplicate ist Zusatzinformation, kein Ersatz für ursprüngliches Ergebnis.
- ACK und bestätigte Deltas ausschließlich nach erfolgreichem Commit, auch bei Duplikaten im selben Tick. Bei Fehler Retry ohne erneute Mutation oder Reload aus durablem Zustand. Client behält unbestätigte Befehle bis terminalem Ergebnis.
- S2 4402eed: Invalid, Expired und commitgebundene ACK-Liste statisch bestätigt. S3 60602ba: Bewegungsanker pro Tick bestätigt. Rest: serverseitiger Spawn, kumulatives Geschwindigkeitsbudget über mehrere Ticks (0,5 m Toleranz nicht pro Tick als zusätzliche Geschwindigkeit gewähren), Inventar, Rechte, Sichtlinie.
- Begrenzte Eingangsqueue und Rate-Limits. Vorschlag für Messung: 20 Edits je Spieler/Tick, Überlast explizit als retryable Busy ohne Fortschreiben der Befehls-ID beantworten; keine still verlorenen Befehle. Globales Budget und Fairness messen, Werte nicht endgültig.
- Versionierte Chunk-Snapshots und Deltas aus demselben Weltzustand.
## S4/S5 – Muss im Slice
- Persistente serverweite EventId (long), Ereigniszähler atomar mit Ereignissen und Tick speichern; NPC-Erinnerungen referenzieren EventId. S5 lokale IDs entweder auf long umstellen oder explizit auf EventId abbilden. Quelle, Ort, Zeit und Unsicherheit erhalten.
- Begrenzter unveränderlicher NPC-Kontext, keine fremden privaten Erinnerungen. Text aus strukturierten Fakten erzeugen. FactCheck bleibt Heuristik; freie Dialoge sind kein Beweis und keine autoritative Faktenquelle.
- ActionGate am Ausführungspunkt erneut anhand aktueller NPC-/Spieler-ID, Distanz, Rechte, Ziel, Ressourcen und Zustandsversion prüfen. Keine direkte Mutation aus Modelltext.
- Begrenzte LLM-Queue, Timeout, Fallback; Simulationsloop wartet nicht auf Modell. Nur vollständig validierte Antwort anzeigen oder sprechen. FirstSayMs ist Diagnose; I10 misst Anfrage bis validierter UI-Ausgabe bzw. TTS-Start. Ziel p95 <2 s für validierte Textantwort als Vorschlag, auf RTX2070 messen; bisheriges S5-Kriterium separat ausweisen.
## Abnahmematrix
Vorhandene Einzeltests sind Teilabdeckung, kein bestandener Integrationstest.
| ID | Szenario / Erwartung | Vorhandene Teilabdeckung |
|---|---|---|
| I01 | Crash vor Commit, Replay: genau eine Wirkung | S2 ReplayAfterRestart + Crash-Harness |
| I02 | Crash nach Commit vor ACK: Originalergebnis | S2 ReplayAfterRestart + ACK-Negativkontrolle |
| I03 | SQL-Fehler, Duplikat im selben Tick: kein vorzeitiges ACK/Delta | S2 FailedCommit, InvalidIds/DuplicatesWaitForCommit |
| I04 | Reconnect, alte/negative/übersprungene ID, andere Nutzlast: Invalid/Expired/Conflict oder Resync | S2 Invalid/Expired, S3 Reconnect; Nutzlastbindung/Lücken offen |
| I05 | 20 Spieler, 5% Verlust, Paketflut/Positionsspam: begrenzte Queue, Bewegungslimit, konsistente Chunks | S3 20-Bot-Lauf, MalformedPackets, ServerRejects; Queue und Langzeitlimit offen |
| I06 | NPC Tierwechsel/Neustart: persistente Ereignis-IDs | S4 Tierwechsel; Persistenzadapter offen |
| I07 | Fremde Erinnerung, Widerspruch, Injection: keine unzulässige Mutation | S5 Prompt/FactCheck/ActionGate; integrierte Autorisierung offen |
| I08 | NPC-Zustand ändert sich während LLM-Anfrage: erneute Prüfung | Neu |
| I09 | 20 parallele Dialoge, Modell aus/Timeout: begrenzte Last, Tick läuft | S5 Einzelfallback; Lasttest neu |
| I10 | Validierte UI-/TTS-Ausgabe: echte Latenz | S5 FirstSay/TotalMs; UI/TTS neu |
## Review und Grenzen
Claude-Review PR #11 eingearbeitet. Keine unabhängige Laufzeitausführung, keine Integration implementiert. S0 Hardware-Gate offen. S6 kann technisch vorbereitet werden, aber Hardwareabnahme und Priorisierung liegen beim Nutzer. Keine Merges.
