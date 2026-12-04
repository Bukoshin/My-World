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

## 2026-12-04 – WASM-Pakete in Estella-Skripten (R2)

- **Beobachtung:** `brotli-wasm` war unter Node gruen, im Estella-Bundle aber kaputt: Estella buendelt `src/` mit esbuild zu einer `scripts.mjs` und kopiert keine `.wasm` daneben; die Glue laedt per `new URL("…wasm", import.meta.url)` -> 404. Der Decoder-Fehler fuehrte ausserdem zu einem Reconnect-Sturm, weil jedes Welcome den Backoff zuruecksetzte.
- **Gegenregel:** Browser-Abhaengigkeiten im echten Bundle-Rezept pruefen (Estellas esbuild, gleiche Optionen, echtes Chromium, Estella-Layout ohne Zusatzdateien), nicht nur unter Node. WASM einbetten oder ueber das Asset-System laden. Lokale, nicht behebbare Fehler nie als voruebergehend behandeln.

## 2026-12-04 – Estella-MCP-Freigabe und Bestaetigungen pruefen (R2)

- **Beobachtung:** Die Schreib-/Play-Freigabe gilt pro Editor-Prozess (`mcp:setAllowWrites`, Abfrage `GET /policy`). Ein `/mcp`-Reconnect startet einen neuen Editor mit `allowWrites:false`. Mehrere Bestaetigungen („freigegeben“, „Play laeuft“) zeigten sich nie im Editor (`/policy` false, `get_play_state.playing` false); der Agent beendete einmal den Turn ohne Rueckmeldung.
- **Gegenregel:** Jede Bestaetigung sofort am System pruefen (`/policy`, `get_play_state`, Logs) und Abweichungen offen melden; nicht warten oder still abbrechen, sondern mit Lesewerkzeugen und Ersatznachweisen weiterarbeiten und den Rest als Blocker dokumentieren.

## 2026-12-04 – Origin der Estella-Play-Realm (R2)

- **Beobachtung:** Die Play-Realm laeuft unter `estella://project/.esengine/play/play.html` und sendet `Origin: estella://project`; R1 erlaubt ohne `--ws-origin` nur localhost-http(s) -> 403.
- **Gegenregel:** Fuer Browser-Clients den tatsaechlichen Origin ermitteln (Forwarder-Log, Upgrade-Probe) und gezielt freigeben, nie `--ws-bind`/Origin pauschal oeffnen.

## 2026-12-04 – Scratch-Verzeichnisse sind fluechtig (R2)

- **Beobachtung:** Ueber Nacht fehlten in der R1-Kopie unter `%TEMP%` Teile von `.git` (Temp-Bereinigung); `estella-bridge.ps1` brach korrekt am HEAD-Check ab.
- **Gegenregel:** Vor Wiederverwendung eines WorkDirs Integritaet pruefen (HEAD, Build-Ausgabe) oder frisch aufbauen; langlebige Testkopien nicht in `%TEMP%`.

## 2026-12-04 – Estella-MCP: an den laufenden Editor anhaengen (R2)

- **Beobachtung:** Der MCP-Server der Session lief im Modus `--editor` und haette beim naechsten Aufruf einen neuen Editor (ohne Freigabe) gestartet. Der vom Menschen gestartete Editor mit `allowWrites:true` war nur ueber `editor-mcp.mjs --attach` (Instanzdatei `%APPDATA%/@estella/editor/mcp-instances/<pid>.json`) erreichbar.
- **Gegenregel:** Bei Freigabe pro Prozess erst `/policy` am laufenden Editor pruefen, dann gezielt per `--attach` anbinden; nie einen Aufruf absetzen, der einen Editor startet.

## 2026-12-04 – Netz-Testlaeufe hinterlassen Verbindungen (R2)

- **Beobachtung:** `verify` mit `R1Link.enabled` liess eine unsichtbare Realm mit offener R1-Verbindung zurueck (Spieler 1 dauerhaft belegt, `1 Spieler` im R1-Log). Der Web-Export wurde deshalb mit `login refused` endgueltig abgewiesen. Der Export braucht zudem die erlaubten Server-Origins in den Projekt-Einstellungen (CSP).
- **Ursache:** Modulzustand (`links`-Map) ueberlebt das App-Ende, weil der Editor die Play-Realm wiederverwendet; ein System allein bemerkt das Quit nicht. Behoben ueber `Plugin.cleanup()`.
- **Gegenregel:** Ressourcen ausserhalb der ECS-Welt (Sockets, Timer) ueber `Plugin.cleanup()` an die App binden. Nach jedem Netzlauf Serverzustand pruefen (verbundene Spieler, Forwarder-Log mit Zeitstempeln). Netz-Sessions an den Lebenszyklus der Welt binden. Fuer parallele Clients verschiedene Spieler-Ids verwenden. CSP-/Origin-Freigaben eng auf `127.0.0.1:<port>` halten.
