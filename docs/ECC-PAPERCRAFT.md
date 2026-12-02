# ECC und Papercraft unter Windows

## ECC

Geprüfter Quellstand: ECC 2.2.3, Commit [4adeee6](https://github.com/affaan-m/ECC/tree/4adeee6732a12d1540f49a4d50a38ce8c97f9a53), MIT. Die lokale Auswahl wird als `ecc-tal@unwritten-ecc` über die nativen Marketplace- und Installationsbefehle von Codex und Claude Code geladen. Es handelt sich um eine lokale Auswahl aus ECC. Ein vollständiges Upstream-Plugin wurde nicht aktiviert.

- Enthalten sind fünf Markdown-Skills: `dotnet-patterns`, `csharp-testing`, `godot-patterns`, `godot-testing` und `architecture-decision-records`. Die Godot-Skills sind GDScript-orientiert. Für Das Tal gelten weiterhin die Godot-.NET-Architektur und die vorhandenen Projektregeln.
- Das Upstream-Codex-Manifest enthält einen Node-basierten SessionStart-Hook und einen Browser-MCP mit `npx`. Upstream-Claude-Code bringt standardmäßig aktivierbare Lifecycle-Hooks für Sitzungsstart, Tool-Aufrufe und Sitzungsende mit. Diese Komponenten, die vollständige Befehlssammlung und offensive Sicherheitsworkflows wurden aus dem Paket ausgeschlossen. Das installierte Paket enthält keine ausführbaren Hooks und keinen MCP-Server.
- Die sieben projektspezifischen Rollen heißen `tal-architecture`, `tal-csharp`, `tal-godot`, `tal-review`, `tal-tests`, `tal-security` und `tal-performance`. In Claude Code sind sie unter `ecc-tal:` registriert. Codex lädt die jeweiligen TOML-Dateien aus dem Benutzerverzeichnis für Agenten. Reviews und Sicherheitsprüfung sind defensiv. Die Rollen folgen den Projektregeln und starten keine Dienste oder Git-Merges.
- Die vorhandenen Konfigurationen wurden vor der Installation bytegenau gesichert. Der lokale Marketplace einschließlich Sicherung liegt unter `%LOCALAPPDATA%/UnwrittenRealms/ECC-4adeee6`. Der Ordner gehört weder in Git noch in weitergegebene Artefakte. Geändert wurden die Pluginregistrierungen und neu angelegte Codex-Rollendateien. Bestehende Basiswerte wurden per TOML- und JSON-Vergleich geprüft.
- Verifiziert wurden `codex plugin list --json`, `claude plugin list`, `claude agents`, Codex-Plugin-Cache und die sieben TOML-Rollen. Agenten wurden zur Prüfung registriert bzw. geparst. Modellläufe mit Projektcode wurden dafür nicht ausgelöst. Neue Sitzungen laden die Installation.
- Zum Rückbau zuerst `codex plugin remove ecc-tal@unwritten-ecc` und `claude plugin uninstall ecc-tal@unwritten-ecc --scope user` ausführen. Anschließend den lokalen Marketplace aus beiden Tools entfernen und nur die sieben dazugehörigen Codex-TOML-Dateien entfernen. Die Sicherung dient der Kontrolle oder gezielten Wiederherstellung einzelner Werte.

## Papercraft

[xikhar/papercraft, Commit 30e9aaf](https://github.com/xikhar/papercraft/tree/30e9aaff8aa244e2237f3ea8921952dcd2e8cda8) steht unter MIT. Bei Übernahme oder Weitergabe von Upstream-Code muss der Copyright- und Lizenzhinweis erhalten bleiben. Das Upstream-Kit ist browserorientiert und enthält HTML-Canvas- und Three.js-Module. Die Godot-Hinweise sind Portierungsnotizen. Ein direkter Godot-Import des Kits wurde nicht nachgewiesen.

Der Upstream-Generator `paper_textures.py` beschreibt wiederholbare Albedo-, Höhen-, Normalen- und Rauheitskarten sowie Masken und nutzt NumPy und Pillow. Für Godot wären diese Karten als Texturen nutzbar. Die Three.js-Materialien, Faltmechanik und Geometrie müssten als Godot-Ressourcen neu umgesetzt werden. Für das Tal passen solche Elemente vor allem zu Baumkronen, Dächern und Dekoration. Beim späteren Einbau müssen editierbare Spielwelt, Trefferabfrage und sichtbare Geometrie zusammenpassen.

Der getrennte [Godot-Prototyp](../prototypes/papercraft-ford/README.md) nutzt eigenständig implementierte, deterministische Papiertexturen und generierte Geometrie. Faltflächen, Schatten, Hütte und vier Baumkronen wurden mit Godot 4.7.2 unter Windows geprüft. Headless-Ausgabe `PAPERCRAFT_STUDY_READY trees=4`, außerdem gerenderte OpenGL-Vorschau. Der Prototyp berührt keine Tal-Spielstände.

Im Tal verwendet der Shader für die Chunk-Oberflächen eine kachelbare 2048er-Papiertextur mit Mipmaps. Dachbahnen und Baumkronen erhalten Falten über die Beleuchtungsnormalen. Feine Falten blenden aus, wenn sie im Bild zu klein werden. Für Blockbearbeitung, Trefferabfrage und Spielstände gelten dieselben Voxeldaten. Die Sichtprüfung und der Vergleich der Renderleistung auf der GPU stehen aus.
