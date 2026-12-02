# R0 – Estella-Reboot: Befunde, Testszene und Kompatibilität

Stand: 2026-12-02. Arbeitsauftrag: Issue #30. Branch: `reboot/estella`. Bearbeiter: Claude Code.

## Ergebnis in Kürze

- **Estella ist verfügbar und lizenzrechtlich passend.** Apache-2.0, Version 0.122.0 vom 2026-12-01, Editor kostenlos. Die Quellen sind verifiziert (siehe unten).
- **Die Testszene läuft reproduzierbar.** Sie enthält Terrain, Third-Person-Steuerung und Kollisionen. Das Projekt liegt in `client-estella/`. Alle 3 Akzeptanztests sind grün, die Gegenproben schlagen wie erwartet fehl. Der Web-Build startet im Browser.
- **MCP funktioniert.** Der Editor wurde über MCP gestartet. Projekt, Gelände, Szene, Tests und Export wurden komplett über MCP-Werkzeuge erstellt und geprüft.
- **Kompatibilität mit dem bestehenden System: bedingt.** Estella eignet sich als **Client** vor dem bestehenden .NET-Server. Es eignet sich **nicht** als Ersatz für Server, Netzwerkprotokoll oder Persistenz, und das ist laut Auftrag auch nicht gewollt. Es gibt zwei harte Lücken:
  1. Estella spricht laut Doku nur **WebSocket**, der Server spricht **LiteNetLib/UDP**. Die Lösung ist ein zusätzlicher WebSocket-Zugang im Server (Vorschlag D-015).
  2. VR gibt es in Estella nur über **WebXR im Web-Build**. Für die native **Steam-Frame-ARM64**-Version (D-012) fehlt der Nachweis. Das ist ein Blocker für den Ersatz des Godot-Clients und muss vor einer Engine-Entscheidung gemessen werden.
- **Keine Produktentscheidung getroffen.** D-015 bleibt ein Vorschlag, bis Alex ihn freigibt.

## 1. Verifizierte Quellen und Versionen

| Was | Befund | Quelle |
|---|---|---|
| Offizielles Repository | `esengine/estella` | https://github.com/esengine/estella |
| Lizenz | Apache License 2.0 (LICENSE-Datei geprüft). Ausnahme laut README: mitgelieferte Spine-Runtimes brauchen eine eigene Spine-Lizenz. Wir nutzen kein Spine. | https://raw.githubusercontent.com/esengine/estella/master/LICENSE |
| Version | v0.122.0, veröffentlicht 2026-12-01 (keine Vorabversion). Eine 0.x-Version, die Releases kommen fast täglich. | https://github.com/esengine/estella/releases/tag/v0.122.0 |
| Editor (Windows) | `Estella-Editor-Setup-0.122.0.exe`, 198 206 334 Bytes. Der SHA-512 stimmt mit `latest.yml` desselben Releases überein. **Der Installer ist nicht Authenticode-signiert.** | Release-Assets |
| Installationsort | `%LOCALAPPDATA%\Programs\estella-editor\` (Benutzerinstallation, still mit `/S /currentuser`). **Die Doku nennt `…\Programs\@estellaeditor\…`, das stimmt für 0.122.0 nicht.** | lokal geprüft |
| Engine-Build | `engine wasm ok — variant=web abi=fd76cc8941885de8 git=519e9f3 builtAt=2026-12-01T11:50:45Z`, Backend WebGL2 | Editor-Log |
| SDK | TypeScript-SDK, liegt dem Editor bei (`resources/sdk-types`), wird pro Projekt nach `.esengine/sdk` gespiegelt. Ein npm-Paket ist nicht dokumentiert. | Editor-Installation, CHANGELOG |
| MCP-Server | `estella-editor` 0.2.0, stdio, Skript `resources/app.asar.unpacked/dist-electron/mcp/editor-mcp.mjs`, braucht Node ≥ 20 (lokal v26.13.1) | https://estellaengine.com/docs/agents/mcp/ |
| Physik 3D | `physics3d` (100 Einheiten pro Meter). Laut README ist das Backend „Jolt oder PhysX“; welches im Web-Build aktiv ist, ist nicht dokumentiert. | Editor-Log, README |

Verwendet wurden nur APIs, die in den mitgelieferten Typdefinitionen (`sdk-types/*.d.ts`), Vorlagen, Beispielen und Skills des installierten Editors stehen oder die die MCP-Werkzeuge selbst beschreiben. `ThirdPersonController` ist im SDK als **`@experimental`** markiert.

## 2. Installation und MCP

- Die Installation erfolgte nach der Prüfung der offiziellen Quelle und des Hashs. Weitere Abhängigkeiten waren nicht nötig: Node.js und .NET 8 waren schon vorhanden.
- **MCP-Konfiguration:** `.mcp.json` im Repo-Wurzelverzeichnis (Projekt-Scope für Claude Code). Sie nutzt `${LOCALAPPDATA}`, enthält also keinen Benutzerpfad und kein Secret. Schreibrechte (`ESTELLA_MCP_ALLOW_WRITES`) sind dort bewusst **nicht** gesetzt: Die Freigabe erfolgt im Editor unter *Window → Connect AI Tools…*. Gilt nur für Windows; für macOS steht der Pfad in der MCP-Doku.
- **Verbindungstest:** Ein minimaler MCP-stdio-Client hat `initialize`, `tools/list` (58 Grundwerkzeuge, weitere in Gruppen über `enable_tools`) und alle hier beschriebenen Werkzeugaufrufe ausgeführt. Der Editor-Host startet beim ersten Aufruf in etwa 2,2 s.
- **Einschränkung:** In dieser Claude-Code-Sitzung wurde der Server nicht als native MCP-Verbindung registriert, weil die `claude`-CLI hier nicht im PATH liegt und neue MCP-Server erst in einer neuen Sitzung geladen werden. Die `.mcp.json` greift beim nächsten Start von Claude Code in diesem Repo; Claude Code fragt dann einmal nach Freigabe.

## 3. Testszene `client-estella/`

Erstellt aus der Editor-Vorlage „3D Starter“, alles über MCP (`create_project`, `terrain_write`, `terrain_apply`, `apply_scene_ops`, `save_scene`):

- **Terrain:** `assets/terrain/valley.esland`, 200 × 200 m, Auflösung 257. Es besteht aus sanftem Rauschen, einem Grat im Westen, einem Hügel im Osten und einem eingeebneten Startplatz. 86 % des Geländes sind begehbar, es gibt keine Klippen und keine Kanten (`creased` 0). Der flache Platzhalterboden der Vorlage wurde entfernt, der Held steht also nur auf der Terrain-Kollision. Beim Start meldet der Editor „Building the ground's collision“.
- **Third-Person:** `CharacterController3D` + `ThirdPersonController` (moveSpeed 340, jumpSpeed 560, kamerarelativ) am Helden, `ThirdPersonCamera` (Abstand 520, Neigung 18°, Hindernisvermeidung an) an der Kamera. Es gibt keinen eigenen Bewegungscode: Die Systeme `walk.ts` und `camera.ts` aus der Vorlage wurden entfernt.
- **Kollisionen:** Drei statische Körper (`RigidBody3D` bodyType 0 + `BoxCollider3D`): Block, Säule und Stufe.

![Testszene im Play-Modus](r0-testszene-play.png)

### Tests und Laufzeitprüfung

| Prüfung | Ergebnis |
|---|---|
| `verify` mit `tests/r0-stand.acceptance.json` (180 Frames) | **bestanden**. Der Held steht bei y ≈ 79. |
| `verify` mit `tests/r0-walk-block.acceptance.json` (240 Frames, W) | **bestanden**. Der Held stoppt am Block bei z = −48, das war 4 von 4 Mal reproduzierbar. |
| Gegenprobe ohne Block (Block deaktiviert) | Test **schlägt fehl** wie erwartet. Der Held läuft durch bis z ≈ −1090 bzw. −1180 (3 von 3). |
| `verify` mit `tests/r0-jump.acceptance.json` (Leertaste) | **bestanden**. y ≈ 180 in der Luft, Stand ≈ 79. |
| Gegenprobe Sprung (`jumpSpeed` 0) | Test **schlägt fehl** wie erwartet (y = 80). |
| Bei jedem `verify` zusätzlich: TypeScript-Build, Szenen-Referenzen, Projekt-Health, Laufzeitfehler, „Bild nicht einfarbig“ | bestanden |
| `get_project_health { target: "web" }` | keine Befunde |
| `export_game { platform: "web" }` | bestanden: 19 Dateien, 6,8 MB (Engine-WASM 2,7 MB, Physik-WASM 1,4 MB) |
| Web-Build im Browser (lokaler statischer Server) | startet ohne Konsolenfehler, Szene und Held sichtbar. **Abweichung:** Das Terrain erscheint rot mit Gitterstreifen statt grün wie im Editor. Ursache: Die Terrain-Layer haben keine `.esterrainlayer`-Dateien. Das Dateiformat ist nicht dokumentiert, deshalb wurde nichts erfunden. Kollision und Steuerung sind davon nicht betroffen. |
| `get_project_health { target: "desktop" }` | **Blocker** `template-missing`: Das native Desktop-Template ist nicht installiert (separater Download über den Editor). **Nicht ausgeführt.** |
| Gamepad, VR/WebXR, Steam Frame | **nicht ausgeführt** (keine Hardware und kein Auftrag in R0) |
| Bestehende .NET-Tests (`claude/slice-server`, `dotnet test tests/World.Tests`) | **30/30 bestanden** (siehe Nachtrag) |

**Befund zur Testmethodik:** Eine einzeln gehaltene Taste ging in etwa der Hälfte der `verify`-Läufe verloren: Der Held lief gar nicht oder nur wenige Frames. Wird `key_down` alle 20 Frames wiederholt, sind die Läufe stabil. Die Akzeptanzdateien tun das. Siehe `tasks/lessons.md`.

## 4. Bestandsaufnahme: was übernommen werden kann

Die Systeme S2–S5 und der Vertical Slice liegen **nicht** auf `main`, sondern auf den Feature-Branches `claude/s2-persistence`, `claude/s3-network`, `claude/s4-npc-tiers`, `claude/s5-llm`, `claude/slice-core`, `claude/slice-server` und `claude/slice-client`. `reboot/estella` zweigt vom aktuellen `main` ab (Planung und Godot-Projekt). In R0 wurde davon **nichts kopiert und nichts geändert**. So entsteht keine zweite Kopie, die auseinanderläuft.

| Baustein (Branch) | Engine-frei? | Mit Estella-Client weiter nutzbar? |
|---|---|---|
| `World.Core`: Voxel-Tal, Bauregeln, Befehle mit Idempotenz-Journal, Inventare, Ereignisse, Dorf, NPCs, Wegfindung, Fallback-Dialog (slice-core) | ja, reines C# | **ja, unverändert auf dem Server.** Der Client führt keine Spiellogik aus. |
| `World.Persistence`: SQLite, eine Transaktion pro Commit, Acks erst nach Commit (S2, slice-core) | ja | **ja, unverändert** |
| `World.Net.GameServer`: serverautoritativ, 20 Hz, Tempolimit, Chunk-Streaming, Acks nach Commit (S3, slice-server) | ja | **ja.** Die Logik bleibt, es fehlt nur ein zusätzlicher Transport (WebSocket), siehe D-015. |
| `World.Net.Protocol`: Nachrichten-IDs, Byte-Layout, Brotli-Chunks | ja | **Format ja, Code nein.** Der Client braucht eine TypeScript-Implementierung desselben Formats. Brotli ist im Browser nicht zuverlässig per `DecompressionStream` verfügbar, also braucht es eine JS-Brotli-Bibliothek (Lizenz prüfen) oder einen anderen Codec nur am WebSocket-Zugang. |
| `World.Net.ClientSession` (LiteNetLib-Client) | ja | **nein**, nur im .NET-Prozess nutzbar. Ihre Regeln (Befehle bis zum Ack halten, Wiederversand nach Reconnect mit derselben ID) werden in TS nachgebaut. |
| `World.Server`: `serve`, `lan`, `gate`, `crashtest` | ja | **ja, unverändert** |
| `tests/World.Tests` (xUnit, inkl. Netzwerk über echtes UDP) | ja | **ja.** Sie bleiben die Absicherung des Servers. |
| S4 NPC-Ebenen, S5 LLM-Anbindung (Spikes) | ja | **ja, serverseitig**, unabhängig von der Client-Engine |
| Godot-Client (`client/`, slice-client): Kamera, Foveation, HUD, Eingabe, `WorldView` | nein (Godot) | **nein.** Estella hat eigene Kamera- und Eingabe-Komponenten. |
| `GreedyMesher`, `VoxelRaycast` (C#, slice-client) | ja | **Algorithmus ja, Code nein.** Estellas `esengine/voxel` erzeugt glatte Oberflächen (Surface Nets), keine Blockwelt. Für Minecraft-artige Blöcke muss der Greedy Mesher nach TS portiert werden. |

Die Testsuite des Servers auf dem Stand `claude/slice-server` ist grün: 30 von 30 Tests, Details im Nachtrag am Ende.

## 5. Kompatibilität mit den Produktvorgaben

| Vorgabe (AGENTS.md / DECISIONS.md) | Estella 0.122.0 | Bewertung |
|---|---|---|
| Server validiert alles, LLM nur Vorschläge, Dedicated Server (D-006, D-014) | Der Client kann reiner Darsteller bleiben; Estellas eigenes Multiplayer (TS-Server über `ws`) wird nicht gebraucht | passt |
| Netzwerk LiteNetLib/UDP (D-007) | dokumentiert ist nur WebSocket (`createSocket`), kein UDP, kein WebRTC | **Lücke**, lösbar durch einen WebSocket-Zugang am Server |
| Persistenz SQLite auf dem Server (D-008) | nicht betroffen | passt |
| Veränderbare Blockwelt (Voxel 1 m, D-010) | 3D-Terrain-Heightfield und Surface-Nets-Voxel vorhanden, aber keine Blockwelt | **Eigenarbeit:** Mesher-Port nach TS |
| Alle Kameramodi (D-011) | Third-/First-Person-Controller, Kamera-Rigs; Isometrie über eigene Kamera | wahrscheinlich machbar, **nur Third-Person in R0 geprüft** |
| Steam Frame nativ ARM64, 90 FPS, mit und ohne VR (D-012) | natives Desktop-Ziel für Windows/macOS/Linux (Linux-ARM64 **nicht dokumentiert**). VR nur über **WebXR im Web-Build** mit WebGL2, nicht nativ | **Blocker für den Ersatz des Godot-Clients**, ungeprüft |
| Foveated Rendering (D-013) | nicht dokumentiert | offen |
| Volle Gamepad-Bedienung (D-004) | Gamepad-Werkzeuge und Eingabe-Aktionen vorhanden (Beispiele `input-actions`, MCP-Gruppe `play`) | wahrscheinlich, **nicht geprüft** |
| Offline / lokaler Host (D-014) | ein Browser- oder Native-Client kann keinen .NET-Server im selben Prozess starten; ein Kindprozess ist nur bei nativem Desktop denkbar | offen |
| Freizügige Lizenzen (D-003) | Apache-2.0 | passt |
| Reifegrad | 0.x, tägliche Releases, Kern-Komponenten `@experimental`, Doku teils veraltet (Installationspfad) | **Risiko:** Version fest pinnen |

## 6. Entscheidungsvorschlag D-015 (nicht freigegeben)

> **D-015 (Vorschlag, 2026-12-02): Estella nur als Client-Kandidat.** Der .NET-Kern (World.Core, World.Persistence, World.Net.GameServer, World.Server) bleibt die einzige Spiellogik und die einzige Autorität. Estella wird höchstens als Client eingesetzt. Dafür bekommt `World.Net` einen zweiten Transport (WebSocket) mit demselben Nachrichtenformat und denselben Regeln: Acks nach Commit, Tempolimit, Befehls-IDs. LiteNetLib bleibt für bestehende Clients. Estellas eigenes Multiplayer- und Persistenzsystem wird nicht genutzt. Ob Estella den Godot-Client ersetzt, entscheidet erst ein Messspike auf der Steam Frame (natives ARM64 und WebXR, 90 FPS). Bis dahin bleibt der Godot-Client der Referenzclient.
>
> Begründung: Der Auftrag lautet, Netzwerk und Persistenz zu erhalten und S2–S5 nicht parallel neu zu bauen. Estella deckt Rendering, Editor und Agenten-Workflow stark ab, aber nicht UDP, natives VR und Blockwelt.
>
> Status: Vorschlag. Die Freigabe durch Alex ist offen. Nach Freigabe wird D-015 in `docs/DECISIONS.md` übernommen. Diese Datei liegt auf den Branches `docs/phase-0-foundation` und `claude/phase0-architektur-roadmap`, noch nicht auf `main`.

## 7. Blocker und Risiken

1. **Steam Frame / VR** (D-012): Estella bietet VR nur über WebXR im Browser. Ob ein Browser auf der Steam Frame WebXR mit 90 FPS liefert und ob es einen nativen Linux-ARM64-Build gibt, ist offen. Solange das nicht gemessen ist, keine Ablösung des Godot-Clients.
2. **Transport:** Ohne WebSocket-Zugang am Server kann der Estella-Client nicht mitspielen. Über TCP gehen die bewusst ungeordneten Kanäle aus S3 (Position sequenced, 8 Weltkanäle) verloren: Head-of-Line-Blocking. Das muss im LAN gemessen werden.
3. **Unsignierter Installer**, 0.x-Version mit sehr schnellen Releases und `@experimental`-APIs. Gegenmaßnahme: Version 0.122.0 pinnen und Updates bewusst prüfen.
4. **Terrain-Layer im Web-Export:** Die Farben weichen ab, weil das Format von `.esterrainlayer` nicht dokumentiert ist.
5. **Desktop-Export** braucht das native Runtime-Template (nicht installiert, nicht geprüft).
6. **Testmethodik:** Gehaltene Tasten gehen in `verify` sporadisch verloren, Gegenmaßnahme siehe lessons.
7. **Kein CI für den Estella-Client:** `verify` braucht den Editor (Electron, GUI-Host). Ein headless Lauf auf Linux-CI ist nicht dokumentiert.

## 8. Nächste Schritte (Vorschlag, je eigener PR)

1. Alex entscheidet über D-015.
2. **R1 – WebSocket-Zugang** in `World.Net`, auf Basis von `claude/slice-server`: gleiche Nachrichten, gleiche Tests, plus Netzwerk-Tests über WebSocket. Keine Änderung an Logik oder Persistenz.
3. **R2 – TS-Protokoll im Estella-Client:** Welcome, ChunkData, BlockDelta, Entities, Ack, mit Wiederversand offener Befehle nach Reconnect. Dazu ein Test gegen einen echten lokalen Server (`World.Server serve`).
4. **R3 – Blockwelt-Darstellung:** Greedy Mesher nach TS portieren, Chunks als Meshes mit `MeshCollider3D`.
5. **R4 – Messspike Steam Frame:** WebXR- und Linux-ARM64-Build, 90 FPS, Gamepad. Dieser Schritt ist das Gate für die Engine-Entscheidung.
6. Terrain-Layer-Dateien klären, sobald Estella das Format dokumentiert (oder über den Editor anlegen und das Ergebnis versionieren).

## Nachtrag: bestehende .NET-Tests

Stand `origin/claude/slice-server` @ `42badc6`, in einem separaten Worktree. Befehl: `dotnet test tests/World.Tests -c Release`. Umgebung: Windows 11, .NET SDK 11.0.100, Zielframework net8.0.

**30 von 30 bestanden, 0 übersprungen, Dauer 40 s.** Darin enthalten sind die Netzwerk-Tests über echtes UDP (Loopback), die Persistenz- und Neustart-Tests sowie das Gate-Szenario. Die Grundlage, die erhalten bleiben soll, ist auf diesem Rechner also grün. Der Prozessabbruchtest (`World.Server crashtest`) und die LAN-Messung wurden in R0 **nicht** ausgeführt.
