# Vorprüfung für Tal-Generator v2

Am 1. Dezember 2026 wurde der lokale Arbeitsstand auf Basis von 771e132 unabhängig geprüft. Er enthält die Generatorrevision für Berge, Seen und die Südküste, das Laden alter Generatorrevisionen sowie die ersten Papercraft-Materialänderungen. Die Prüfung dieses Zwischenstands aktualisierte keine Windows-Ausgabe.

- `dotnet test World.sln -c Release --no-restore` lief mit 138 bestandenen Tests.
- `dotnet build "client/Unwritten Realms.csproj" -c ExportRelease --no-restore` lief ohne Warnungen und Fehler.
- Der Testlauf deckte die neuen Generator- und Altstandfälle unter `ValleyTests` ab. Godot-Shader, tatsächlicher Windows-Export und Sichtprüfung sind durch diesen .NET-Lauf noch nicht abgenommen.

Am 2. Dezember 2026 folgten ein getrennter Windows-Export, ein erfolgreicher Starttest und eine D3D12-Sichtprüfung an der Furt. Das gerenderte Bild zeigt Papierstruktur im Strohdach und in den Baumkronen. Die entfernten Landschaftsregionen waren in diesem Bildausschnitt nicht sichtbar. Der lokale Spieleinstieg wurde nicht ersetzt.

Zwei Spielstände aus der Sicherung vom 30. November 2026 ließen sich mit dem neuen Server aus getrennten Kopien laden. Beide Kopien bestanden SQLite integrity_check und behielten die Generatorrevision 1. Die SHA-256-Prüfsummen der beiden Originale blieben gleich.

## Erreichbarkeit der neuen Regionen

Für Seed 42 prüfte ein isoliertes .NET-Programm sämtliche Geländespalten mit Vierer-Nachbarschaft und höchstens einer Höhenstufe pro Schritt. Der Startpunkt lag beim Dorf. Beide Berggipfel waren auf trockenem, zusammenhängendem Gelände erreichbar. Die nächsten erreichbaren Uferpunkte lagen 57 beziehungsweise 68 Zellen von den Seemittelpunkten entfernt. Die Südküste erreichte der Test bis auf drei Zellen an der geprüften Koordinate. Die Prüfung umfasst Terrain und Brücke. Gebäudekollisionen, Wälder, Spielereingaben und die Sichtprüfung ferner Regionen waren nicht Teil dieses Tests.
