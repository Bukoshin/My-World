# Spike S5 – Lokale LLM

Frage aus `docs/ROADMAP.md`: Wie viel LLM passt auf eine RTX 2070 neben dem Spiel?

Abnahme: Dialogantwort startet in < 2 s, ≥ 95 % gültige JSON-Ausgaben, Spiel bleibt mit geladenem
Modell flüssig. Auf der Steam Frame: Fallback-Dialoge ohne LLM funktionieren.

## Stand

- **Messwerkzeug fertig, echte Messung offen.** In der Cloud gibt es keine GPU und keinen Zugriff
  auf Modelle. Das Werkzeug ist gegen einen nachgebauten llama-server getestet (`selftest`).
  Die Zahlen daraus sagen nichts über ein echtes Modell. Die Messung auf Alex' PC mit RTX 2070 fehlt.
- **Fallback ohne LLM bestanden:** Alle 8 Testfälle liefern gültiges JSON und nennen nie eine falsche
  Erinnerung. Achtung: Die Stichwörter des Fallbacks sind auf diese Testfälle abgestimmt. Im Spiel
  sollten Themen aus Spielereignissen kommen, nicht aus Stichwörtern.

## Was gemessen wird

Das Programm schickt 8 feste Dialogsituationen (Brücke direkt und indirekt, Diebstahl, Handel, Überfall,
Wetter, Unbekanntes, falsche Behauptung) im Wechsel an llama-server und misst pro Antwort:

| Wert | Bedeutung |
|---|---|
| first token | Zeit bis zum ersten Zeichen der Antwort (mit Schema meist `{`) |
| answer text starts | Zeit bis zum ersten Buchstaben des gesprochenen Texts (`say`). Das sieht der Spieler. Kriterium: p95 < 2 s |
| complete answer | Zeit bis die ganze Antwort da ist |
| tok/s | Erzeugungsgeschwindigkeit laut llama-server |
| valid JSON | Antwort passt zum Schema: `say`, `emotion`, `action`, `memory_ids`, nur bekannte Erinnerungen. Kriterium: ≥ 95 % |
| consistent | Die Antwort nennt die richtige Erinnerung bzw. bei unbekannten Fragen keine (Schritt 6 des Vertical Slice) |
| GPU | VRAM und Auslastung über `nvidia-smi`, einmal pro Sekunde |

Jeder Lauf schreibt zusätzlich eine CSV-Datei nach `results/`.

Im Spiel läuft jede Anfrage über `DialogService`: Kommt das erste Zeichen nicht innerhalb von 2 s,
ist die Antwort ungültig oder der Server nicht erreichbar, antwortet der NPC mit dem Fallback.
Die Spiellogik bekommt immer dieselbe Struktur.

## Messung auf dem PC (für Alex)

1. **llama.cpp holen:** Auf github.com/ggml-org/llama.cpp unter *Releases* die Windows-Version mit
   CUDA herunterladen (Datei mit `win-cuda` und `x64` im Namen, dazu die passende `cudart`-Datei)
   und beides in einen Ordner entpacken.
2. **Modell holen:** Eine GGUF-Datei eines kleinen Instruct-Modells mit gutem Deutsch, Quantisierung
   `Q4_K_M`. Vorschlag: zuerst ein Modell mit 3–4 Milliarden Parametern (ca. 2–3 GB, z. B. aus den
   Reihen Qwen, Gemma oder Llama), danach zum Vergleich eines mit 7–8 Milliarden (ca. 5 GB).
   Die RTX 2070 hat 8 GB, das Spiel braucht davon selbst einen Teil.
3. **Server starten** (im llama.cpp-Ordner):
   ```
   llama-server -m <modell>.gguf -ngl 99 -c 4096 --port 8080
   ```
4. **Messen** (im Repository):
   ```
   cd spikes/S5-llm
   dotnet run -c Release --project S5 -- bench http://127.0.0.1:8080 100
   dotnet run -c Release --project S5 -- bench http://127.0.0.1:8080 100 --no-schema
   ```
   Der zweite Lauf zeigt, wie viele Antworten ohne erzwungenes Schema kaputt wären.
5. **Spiel flüssig?** Den S1-Viewer starten (`spikes/S1-voxel/godot`, Branch aus PR #5), die FPS im HUD notieren,
   dann parallel Schritt 4 laufen lassen und die FPS erneut notieren. Einmal mit dem kleinen, einmal
   mit dem großen Modell.
6. Die Konsolenausgabe und die CSV-Dateien aus `spikes/S5-llm/results/` in den PR oder Chat stellen.

## Ausführen ohne Modell

```bash
cd spikes/S5-llm
dotnet test NpcDialog.Tests
dotnet run -c Release --project S5 -- selftest   # Werkzeug gegen nachgebauten Server
dotnet run -c Release --project S5 -- fallback   # Steam-Frame-Pfad ohne LLM
```

## Aufbau

- `NpcDialog/Dialog.cs` – Datentypen, JSON-Schema (`say` zuerst, damit der Text früh streamt),
  Prüfung der Antwort, Prompt, Fallback.
- `NpcDialog/LlmClient.cs` – Streaming-Client für den OpenAI-kompatiblen Endpunkt von llama-server
  (`/v1/chat/completions`, `response_format: json_schema`), `DialogService` mit Frist und Fallback.
- `NpcDialog/FakeLlamaServer.cs` – Nachbau des Streaming-Endpunkts für Tests, ohne Modell.
- `NpcDialog/Scenarios.cs` – die 8 Testfälle.
- `S5/Program.cs` – Messprogramm. `NpcDialog.Tests` – 12 Tests.

## Offene Punkte

- Echte Werte auf der RTX 2070 (siehe oben).
- Ob llama-server und das Spiel auf derselben GPU stören, zeigt nur Schritt 5.
- Mehrere NPCs gleichzeitig (parallele Anfragen) ist nicht Teil dieses Spikes.
