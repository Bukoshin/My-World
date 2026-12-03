# client-estella – R0-Testszene (Estella)

Isolierter, minimaler Estella-Client für den Reboot-Spike R0 (Issue #30). Er ersetzt nichts: Godot-Client (`client/`) und der .NET-Kern mit Server, Netzwerk und Persistenz (Branches `claude/slice-*`, S2–S5) bleiben unverändert. Befunde und Kompatibilitätsentscheidung: [docs/estella/R0-REPORT.md](../docs/estella/R0-REPORT.md).

## Inhalt

| Pfad | Zweck |
|---|---|
| `project.esproject` | Projektdatei, erzeugt aus der Editor-Vorlage „3D Starter“ (Estella 0.122.0) |
| `assets/scenes/main.esscene` | Testszene: Terrain „valley“, Held mit `CharacterController3D` + `ThirdPersonController`, Kamera mit `ThirdPersonCamera`, drei statische Hindernisse (`RigidBody3D` + `BoxCollider3D`) |
| `assets/terrain/valley.esland` | Gelände als Quelltext (200 × 200 m, Hügel, Westgrat, ebener Startplatz); Höhen- und Splatmap daneben sind daraus erzeugt |
| `src/main.ts` | lädt nur `esengine/gameplay`; Bewegung und Kamera sind Szenen-Komponenten, kein eigener Bewegungscode |
| `tests/*.acceptance.json` | Akzeptanztests für das MCP-Werkzeug `verify` |

Einheit: 100 Welteinheiten = 1 m (Estella-Standard).

## Starten (reproduzierbar)

Voraussetzung: Windows, Estella Editor 0.122.0 (offizieller Installer aus https://github.com/esengine/estella/releases/tag/v0.122.0), für MCP zusätzlich Node.js ≥ 20.

1. Editor öffnen → *Open Project* → diesen Ordner `client-estella` wählen.
2. **F5** startet die Szene, **Esc** beendet sie.
3. Steuerung: **WASD** laufen (kamerarelativ), **Leertaste** springen, Maus dreht die Kamera.

Web-Build ohne GUI-Klicks: über MCP `export_game { platform: "web" }` (schreibt `dist-web/`, nicht versioniert), dann z. B.

```
python -m http.server 8731 --bind 127.0.0.1 --directory dist-web
```

und `http://127.0.0.1:8731` im Browser öffnen.

## Tests

Die Akzeptanztests laufen über das Editor-MCP (`verify`), das Spiel wird dabei deterministisch Frame für Frame gestepped:

| Datei | Prüft |
|---|---|
| `tests/r0-stand.acceptance.json` | Held steht nach 3 s auf dem Terrain (es gibt keinen flachen Boden mehr, nur die Terrain-Kollision) |
| `tests/r0-walk-block.acceptance.json` | W läuft vorwärts; der Block bei z = −150 hält den Helden auf |
| `tests/r0-jump.acceptance.json` | Leertaste lässt den Helden vom Terrain abspringen |

Aufruf aus einem MCP-Client, z. B. Claude Code mit der `.mcp.json` im Repo-Wurzelverzeichnis:

```
open_project { root: "<Pfad>/client-estella" }
verify { acceptance: "tests/r0-walk-block.acceptance.json" }
```

`verify` prüft außerdem: TypeScript baut, Szene ohne tote Referenzen, Projekt-Health, keine Laufzeitfehler, Bild nicht einfarbig.

## R2-Netzwerkspike

Der Einstieg ist `EstellaSession` in `src/network/session.ts`. Die Session liefert
Serverzustand sowie Nachrichten fuer UI oder Mesher und nutzt WebSocket und den
Brotli-Decoder `brotli-wasm` 3.0.1 (Apache-2.0/MIT). Der Spielerslot wird vor
dem ersten Edit durch Welcome synchronisiert. Die Netzwerkschicht hat einen
eigenen TypeScript-Build. Die R0-Szene wird weiterhin im Estella-Editor gebaut.

`npm ci --ignore-scripts --no-audit --no-fund`, `npm run build` und `npm test`
bauen und pruefen das Netzwerkmodul. `npm run test:integration` benoetigt Node
mit nativem WebSocket, die vier R1-Umgebungsvariablen des Orchestrators und den
Release-Build des gepinnten Servers. R1 bindet UDP an alle Schnittstellen.
Fuehre den Test in einer Netzumgebung mit ausschliesslich Loopback aus.

Isolierte Loopback-Umgebung (Docker Desktop, Linux-Engine), nach `npm ci` und
`npm run build`:

```
.\tests\loopback\run.ps1 -R1Repo <Repo mit dem R1-Commit> -WorkDir <leeres Scratch-Verzeichnis>
```

Das Skript klont den gepinnten R1-Commit byte-genau in `WorkDir`, baut ihn im
Container (nur dieser Schritt hat Netz fuer NuGet) und fuehrt danach R1-Tests,
Client-Unit-Tests und den Integrationstest in einem Container mit
`--network none` aus (nur `lo`). Es aendert keine Firewall- oder
Sicherheitseinstellung. Jede Stufe meldet `EXIT <stufe>=<code>`.

Brotli: Unter Node laedt `tests/brotli-node.mjs` dieselbe `pkg.web`-WASM-Glue aus
der lokalen `.wasm`-Datei, weil Node `file:`-URLs nicht per `fetch` laden kann.
Im Estella-Build nutzt `createChunkDecoder()` den ESM-Einstieg von `brotli-wasm`;
das Laden der WASM-Datei im Estella-Bundle ist noch nicht geprueft.
