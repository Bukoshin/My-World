# Fallende Bäume im PC-Slice

Entwurf nach direkter Claude-Code-Prüfung, von Codex abgeglichen. Dieses Paket baut auf der integrierten Vorschau v6 auf.

## Spielablauf

Ein Fällhieb am Stammfuß löst den Baum vollständig. Spieler und NPC-Holzfäller verwenden denselben serverseitigen Ablauf. Der Client zeigt den Stamm kippen und auf dem Gelände aufkommen. Holz entsteht erst, wenn der liegende Stamm zerlegt wird. Das Fällen allein vergibt keine Stammblöcke im Inventar.

## Technische Umsetzung

1. Der Spielkern identifiziert generierte Bäume anhand ihrer Stammkoordinate und prüft Stammfuß, Werkzeugreichweite und vorhandene Log-Blöcke. Eine Welt speichert die Stammkoordinate als stabile ID. Bestehende teilweise abgebaute Bäume liefern höchstens das noch vorhandene Holz.
2. Berechne eine ganzzahlige Fallrichtung aus der serverseitig feststehenden Akteursposition. Ermittle sichere, zusammenhängende Ruhefelder anhand des aktuellen Geländes. Prüfe Hindernisse und belegte Zellen in fester Reihenfolge. Ein blockierter Baum behält sein Holz.
3. Speichere den Übergang aus aufrechten Voxeln in eine liegende Stammrepräsentation zusammen mit den Änderungen in derselben Transaktion. Es gibt genau eine autoritative Holzmenge. Verwende den vorhandenen Befehlsjournal- und Commitpfad für Wiederholungen.
4. Die Serverdaten bestimmen Start, Endlage und Zerlegbarkeit. Der Client visualisiert den Fall anhand dieser Daten. Ein neu verbundener Client zeigt den gespeicherten Zustand ohne erneutes Fällen. Ein Darstellungsereignis und Voxel-Updates können sich auf getrennten Netzwerkkanälen überholen. Der Client ordnet sie über Baum-ID und bestätigten Tick zu.

## Abnahme

- Ein Fällvorgang am Stammfuß lässt einen Baum kippen und vergibt kein direktes Holz. Zerlegen liefert genau das noch vorhandene Holz. Doppelte Befehle liefern keine zusätzlichen Stämme.
- Spieler und Holzfäller verwenden die gleiche Regel. Die Holzbilanz des Brückenszenarios erfasst aufrechte Stämme, liegendes Holz und Inventare jeweils genau einmal.
- Zwei LAN-Clients sehen dieselbe Endlage, auch am Hang und neben einem Hindernis. Ein Neustart beim Fällen oder vor dem Zerlegen erhält den letzten bestätigten Zustand.

## Vorschau-Integration

- Der Server sammelt das Fällereignis zusammen mit ausstehenden Blockänderungen. Nach erfolgreichem SQLite-Commit sendet er Stammposition, Fallrichtung, die geordneten Landekoordinaten und den Tick an Clients, die den Stamm-Chunk bereits geladen haben. Der Hinweis läuft auf demselben geordneten Kanal wie Änderungen an diesem Chunk.
- Die Vorschau zeigt eine Kippbewegung um den Stammfuß. Am Ende erreicht jedes animierte Segment seine vom Server gemeldete Zelle, auch wenn die Zellen auf einem Hang unterschiedliche Höhen haben. Holzabbau, Kollisionszellen und dauerhafte Endlage ergeben sich aus den serverseitig geänderten Voxeln. Eine freie Starrkörpersimulation mit rollenden Stämmen gehört nicht zu diesem Darstellungsstand.
- Der Netztest simuliert einen fehlgeschlagenen Commit. Nach erneuter erfolgreicher Speicherung müssen beide Clients genau einen identischen Fallhinweis erhalten. Neustart und Chunkvergleich prüfen die dauerhafte Endlage.