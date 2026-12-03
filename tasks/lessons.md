# Lessons

## 2026-12-02 – Estella `verify`: gehaltene Tasten gehen sporadisch verloren (R0)

- **Beobachtung:** Ein einzelnes `key_down` (gehalten über 220 Frames) bewegte den Helden in etwa der Hälfte der `verify`-Läufe gar nicht oder nur wenige Frames; derselbe Test war mal grün, mal rot. Die erste Gegenprobe (Block entfernt) war dadurch scheinbar „grün“ für den falschen Grund (Held lief gar nicht).
- **Ursache (Vermutung, nicht bestätigt):** Der Tastenzustand der Play-Realm wird zurückgesetzt, vermutlich beim Fokuswechsel des Editorfensters.
- **Gegenregel:** In Akzeptanztests gehaltene Tasten alle 20 Frames erneut als `key_down` senden. Jeden Bewegungstest mit Gegenprobe absichern und tatsächliche Werte lesen (z. B. per absichtlich falscher Erwartung als Sonde), nicht nur pass/fail. Nicht-Determinismus erst durch mehrfache Wiederholung (≥ 3×) ausschließen.

## 2026-12-02 – Herstellerdoku gegen Installation prüfen (R0)

- **Beobachtung:** Die Estella-Doku nennt `%LOCALAPPDATA%\Programs\@estellaeditor\…` als MCP-Pfad, 0.122.0 installiert nach `…\Programs\estella-editor\…`; `open_project` heißt dort `root`, nicht `path`; `set_play` erwartet `state: "playing" | "paused" | "stopped"`.
- **Gegenregel:** Pfade und Argumente aus der installierten Version ablesen (`tools/list`-Schemas, `sdk-types/*.d.ts`, mitgelieferte Vorlagen), nicht aus Webdoku oder Zusammenfassungen übernehmen.

## 2026-12-03 – TS 5.9: `Uint8Array` ist generisch (R2)

- **Beobachtung:** `npm run build` brach mit TS2345 ab: `Uint8Array<ArrayBufferLike>` ist nicht `Uint8Array<ArrayBuffer>` (moeglicher `SharedArrayBuffer`). Ursache war ein Feld `login: Uint8Array` ohne Typargument.
- **Gegenregel:** Encoder-Rueckgaben und Felder, die an `WebSocket.send` gehen, explizit als `Uint8Array<ArrayBuffer>` typisieren (`new Uint8Array(n)` liefert das bereits). Keine `as`-Casts und keine `!`-Assertions.

## 2026-12-03 – Loopback-Tests: Zeilenenden und Netzisolation (R2)

- **Beobachtung:** Byte-Vergleich von `r1-vectors.json` scheitert, wenn R1 mit `core.autocrlf=true` geklont wird (Blob LF, Arbeitskopie CRLF). Ein mit CRLF ausgechecktes `.sh` laeuft im Linux-Container nicht.
- **Gegenregel:** Referenzstaende byte-genau klonen (`clone -c core.autocrlf=false`), Textvergleiche zeilenendenneutral, Shell-Skripte per `.gitattributes` auf `eol=lf`. Server, die UDP an alle Schnittstellen binden, nur in `docker run --network none` starten und vorher `lo` als einzige Schnittstelle pruefen.

## 2026-12-03 – Zwei Sessions im selben Worktree (R2)

- **Beobachtung:** Eine zweite Claude-Session bearbeitete parallel denselben Worktree; eine Testdatei aenderte sich zwischen Lesen und Testlauf.
- **Gegenregel:** Vor Commit/Push `ListAgents` und `git status`/Zeitstempel pruefen, Peer-Sessions anschreiben und genau eine Session committen und pushen lassen.

## 2026-12-03 – Auch Referenz-Testsuites binden Netz (R2)

- **Beobachtung:** Der Pflichtbefehl `dotnet test` der R1-Referenz wurde auf dem Host ausgefuehrt, bevor geprueft war, wie die Tests binden. LiteNetLib (`NetManager.Start(port)`) bindet UDP an alle Schnittstellen, auch in den xUnit-NetworkTests. Auf dem Host schlug zudem ein Timing-Test fehl (44/45), isoliert nie.
- **Gegenregel:** Vor dem ersten Lauf fremder Server- oder Testsuites die Bind-Adressen im Code pruefen (`Start(`, `Bind`, `IPAddress.Any`). Alles mit Netzserver nur ueber `tests/loopback/run.ps1` ausfuehren, auch reine Unit-Test-Projekte.
