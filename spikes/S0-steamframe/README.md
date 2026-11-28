# Spike S0: Godot C# auf der Steam Frame

**Frage:** Läuft ein Godot-4.7-Projekt mit C# nativ auf der Steam Frame, in VR und ohne VR, mit 90 FPS? Fällt C# dort aus, wird D-006 (engine-freier .NET-Kern) neu entschieden, bevor weiterer Code entsteht.

Wegwerf-Projekt. Es ist absichtlich getrennt von `client/`.

## Plan

- [x] Minimales Godot-4.7-C#-Projekt: OpenXR an, Mobile-Renderer, Testszene mit 4096 Würfeln (MultiMesh)
- [x] Messung im Spiel: Framezeiten (p50/p95/p99/max), Frames über 11,11 ms, Startzeit, GC-Pausen und GC-Zählungen, Architektur, Renderer, GPU
- [x] Unit-Tests für die Statistik (`../S0-steamframe.Tests`)
- [x] C#-Build gegen Godot.NET.Sdk 4.7.2 geprüft (Linux x86-64, ohne Editor)
- [ ] Alex: Export und Messläufe auf PC und Steam Frame (Schritte unten)
- [ ] Ergebnisse in `RESULTS.md` eintragen und bewerten

## Was im Cloud-Container geprüft wurde und was nicht

| Geprüft | Nicht geprüft |
|---|---|
| `dotnet build` des Projekts gegen Godot.NET.Sdk 4.7.2: 0 Fehler, 0 Warnungen | Start im Godot-Editor (kein Godot im Container) |
| 5 Unit-Tests der Statistik bestanden | Export für Linux ARM64 oder Android |
| | Lauf auf der Steam Frame, OpenXR, jede Leistungszahl |

## Schritte für Alex

Voraussetzung: Godot 4.7.2 .NET, Export-Templates 4.7.2, Steam Frame im Entwicklermodus ([Steamworks: Godot auf Steam Frame](https://partner.steamgames.com/doc/steamhardware/steamframe/engines/godot)).

1. **Am PC öffnen:** `spikes/S0-steamframe/project.godot` im Godot-Editor öffnen, einmal **Build** drücken, dann **F5**. Es sollte die Würfelfläche mit einer Statistik oben links erscheinen. Nach 60 Sekunden beendet sich das Programm und schreibt die Ergebnisse.
2. **Export Linux ARM64** (Hauptweg): Projekt → Exportieren → Linux hinzufügen, Name `Steam Frame Arm64`, Architektur `arm64`. Exportieren und mit dem Steam DevKit Tool auf die Brille übertragen.
3. **Export Android** (Alternative, falls 2 scheitert): Android-Build-Template installieren, Export-Profil `Steam Frame`, „Use Gradle Build“ an, XR-Modus OpenXR.
4. **Messläufe** (Argumente nach `--`):
   - VR kurz: ohne Argumente (60 s)
   - Ohne VR (virtueller Bildschirm): `-- --flat`
   - GC-Belastung: `-- --gc-stress=64`
   - Abnahmelauf: `-- --duration=3600` jeweils in VR und mit `--flat`
5. **Ergebnisse holen:** Pro Lauf entstehen `s0_<Zeit>_summary.json` und `s0_<Zeit>_frames.csv` im Godot-Benutzerordner. Den Pfad gibt das Programm am Ende im Log aus. Die Dateien bitte in einen PR unter `spikes/S0-steamframe/results/` legen.
6. **Reprojektion:** Godot sieht nicht, ob die Brille Frames reprojiziert oder verwirft. Bitte dafür die Leistungsanzeige der Steam Frame während des Laufs ablesen oder fotografieren.

## Bestanden, wenn

- Das C#-Build startet nativ (ARM64 bzw. Android) auf der Steam Frame, in VR und ohne VR.
- p99 der Framezeit ≤ 11,11 ms in beiden Modi im 60-Minuten-Lauf, ohne Reprojektion als Ersatz.
- GC-Pausen verursachen keine Frames über Budget (Vergleich mit und ohne `--gc-stress`).
- Startzeit und Thermik sind dokumentiert.

Die Testszene ist bewusst leicht. Bestehen heißt nur, dass die Toolchain trägt. Ob die echte Voxelwelt 90 FPS hält, klären S1 und S6.
