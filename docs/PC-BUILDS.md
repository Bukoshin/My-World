# PC-Builds

Der lokale Spieleinstieg ist `obj/Das-Tal-Aktuell/Das Tal.exe` im Worktree `.worktrees/falling-tree-preview`. `obj/Das-Tal-Aktuell-Windows-x64.zip` enthält denselben Build für die Weitergabe oder Wiederherstellung. `BUILD.txt` nennt in beiden Ausgaben dieselbe geprüfte Revision.

Frühere Vorschauen sind Teststände aus der Entwicklung. Sie existieren als komprimierte Pakete im Verzeichnis `obj/Archiv`. Eine ältere Version dient nur der gezielten Reproduktion. Bei der Bereinigung werden Spielstände, Godot-Vorlagen, Quelldateien, Worktrees und GitHub-PRs erhalten. Doppelte entpackte Ausgaben lassen sich aus den archivierten ZIPs wiederherstellen.

Für einen neuen Build zuerst Windows-Export, Rauchtest und ZIP-Inhalt prüfen und dann den lokalen Spieleinstieg aktualisieren. Die vorherige Ausgabe im Archiv sichern und vorläufige entpackte Kopien nach der Prüfung in den Papierkorb legen. Für den LAN-Test brauchen alle dieselbe Ausgabe. Die Weltdatei liegt separat im Benutzerordner und wird bei einem Update nicht ausgetauscht.
