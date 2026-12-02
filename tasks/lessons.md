# Lessons

## 2026-12-02 – Estella `verify`: gehaltene Tasten gehen sporadisch verloren (R0)

- **Beobachtung:** Ein einzelnes `key_down` (gehalten über 220 Frames) bewegte den Helden in etwa der Hälfte der `verify`-Läufe gar nicht oder nur wenige Frames; derselbe Test war mal grün, mal rot. Die erste Gegenprobe (Block entfernt) war dadurch scheinbar „grün“ für den falschen Grund (Held lief gar nicht).
- **Ursache (Vermutung, nicht bestätigt):** Der Tastenzustand der Play-Realm wird zurückgesetzt, vermutlich beim Fokuswechsel des Editorfensters.
- **Gegenregel:** In Akzeptanztests gehaltene Tasten alle 20 Frames erneut als `key_down` senden. Jeden Bewegungstest mit Gegenprobe absichern und tatsächliche Werte lesen (z. B. per absichtlich falscher Erwartung als Sonde), nicht nur pass/fail. Nicht-Determinismus erst durch mehrfache Wiederholung (≥ 3×) ausschließen.

## 2026-12-02 – Herstellerdoku gegen Installation prüfen (R0)

- **Beobachtung:** Die Estella-Doku nennt `%LOCALAPPDATA%\Programs\@estellaeditor\…` als MCP-Pfad, 0.122.0 installiert nach `…\Programs\estella-editor\…`; `open_project` heißt dort `root`, nicht `path`; `set_play` erwartet `state: "playing" | "paused" | "stopped"`.
- **Gegenregel:** Pfade und Argumente aus der installierten Version ablesen (`tools/list`-Schemas, `sdk-types/*.d.ts`, mitgelieferte Vorlagen), nicht aus Webdoku oder Zusammenfassungen übernehmen.
