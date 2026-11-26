# Windows-11-Abnahme

Führe die Abnahme mit genau dem Installer durch, der ausgeliefert werden soll. Vermerke Version, SHA-256, Windows-Build, getestete Apps und das Ergebnis. Verwende Testinhalte und einen Testbenutzer auf einem frischen Windows 11 ohne vorinstallierte .NET-Desktop-Laufzeit.

| Prüfung | Erwartetes Verhalten |
| --- | --- |
| Installation | Der Installer läuft im Standardbenutzerkonto. Der Startmenüeintrag startet die App im Tray. Über Doppelklick und das Kontextmenü lassen sich die Einstellungen öffnen. |
| Windows-Kürzel | Bei aktivem PowerClipboard öffnet `Win+V` den Verlauf genau einmal. `Win+.` und die einzelne Windows-Taste funktionieren wie gewohnt. Nach Wechsel auf ein alternatives Kürzel und nach dem Beenden öffnet `Win+V` wieder die Windows-Zwischenablage. |
| Benutzerdefinierte Kürzel | Ein freies Kürzel öffnet den Verlauf. Ein erkanntes belegtes Kürzel löst eine Warnung aus. Beim Abbruch bleibt das bisherige Kürzel aktiv. |
| Direkteinfügen | In Notepad, einem Browser-Textfeld und Office jeweils zwei verschiedene Inhalte kopieren. Mit `Win+V` den älteren Eintrag wählen. Er landet im ursprünglichen Feld und bleibt in der Zwischenablage. Bei nicht verfügbarem Zielfokus bleibt der Inhalt zum manuellen Einfügen verfügbar. |
| Positionierung und Fokus | Die Einfügemarke an mehrere Stellen innerhalb desselben Textfelds bewegen und den Verlauf jeweils neu öffnen. Das Fenster folgt der Einfügemarke und der Cursor im Textfeld bleibt sichtbar. Erst ein Klick in die Suche oder ein erneuter Druck des Öffnungskürzels aktiviert das Suchfeld. Alle drei Positionen mit zwei Monitoren bei unterschiedlicher Skalierung prüfen. |
| Verlauf scrollen | Mit mehreren sichtbaren und weiteren Einträgen scrollen. Das Mausrad scrollt weich. Ziehen, Loslassen und Klicks auf die Scrollbahn halten das Menü offen und wählen keinen Eintrag aus. |
| Sitzung und Neustart | Im Standardmodus enthält ein Neustart der App die vorherigen Einträge nicht. Nach Aktivierung der lokalen Speicherung bleiben Einträge und Reihenfolge über App- und Windows-Neustarts erhalten. Beim Ausschalten wird die gespeicherte Verlaufskopie gelöscht. |
| Inhalte | Unicode-Text und RTF, ein Bild und mit aktivierter Dateioption einen Explorer-Pfad wiederherstellen. Für virtuelle Dateien eine unterstützende Quelle wie klassisches Outlook mit Testanhängen verwenden. Prüfen, ob alle Dateien verfügbar sind und ob eine vorhandene Klartextdarstellung bei fehlendem Original verfügbar bleibt. |
| Autostart | Den Autostart einschalten und sich neu anmelden. PowerClipboard erscheint im Tray. Ausschalten, erneut anmelden und prüfen, dass es nicht startet. |
| Deinstallation | PowerClipboard über das Tray beenden. Deinstallieren und prüfen, dass Dateien, Startmenüeintrag und der zu dieser Installation gehörende Autostarteintrag entfernt sind. Einstellungen und optional gespeicherter Verlauf bleiben erhalten. `Win+V` öffnet wieder die Windows-Zwischenablage. |

## Lokaler Abnahmestand für 0.1.0

- **Windows 11, Build 26300.** Das x64-MSI wurde in einen separaten Benutzerordner installiert, gestartet und deinstalliert. Die App lud den mitgelieferten CLR aus diesem Ordner und öffnete beim Start kein Hauptfenster. Der Menüeintrag und die .NET-Lizenzhinweise waren vorhanden. Beim Deinstallieren wurden die Testinstallation, der Startmenüeintrag und der für diese Installation gesetzte Autostarteintrag entfernt.
- **Getrennte Testprozesse.** Der Sitzungsverlauf war nach dem Neustart leer. Der gespeicherte Verlauf behielt Einträge und Reihenfolge. Das Deaktivieren der Speicherung löschte die Verlaufskopie.
- **Synthetische OLE-Formate.** Zwei indizierte Dateistreams mit drei beziehungsweise null Byte und ein registriertes benutzerdefiniertes Format blieben bytegenau erhalten. Bei einer unvollständigen virtuellen Dateigruppe blieb der angebotene Klartext verfügbar.
- **Windows-Kürzel.** Installation des Hooks für `Win+V` und Freigabe beim Wechsel auf ein anderes Kürzel wurden über die Windows-API geprüft. Die Tastenfolge auf dem physischen Desktop bleibt offen.
- **Offen.** Frisches Windows ohne installierte Laufzeit, `Win+V` und `Win+.` am Desktop, Direkteinfügen in Browser und Office, Monitore mit unterschiedlicher Skalierung, echte virtuelle Dateiquellen und die Anmeldung mit aktiviertem und deaktiviertem Autostart.

## Ergänzung für 0.1.1

- Das MSI wurde erneut installiert, gestartet und deinstalliert. Der Start im Tray mit der mitgelieferten Laufzeit sowie die Bereinigung des Autostarteintrags wurden bestätigt.
- Getestet wurden die Position an verschiedenen Einfügemarken desselben Felds, der Ausweichpunkt am Bildschirmrand und die Cursor-Erkennung über UI Automation in einem WPF-Textfeld. Ein natives Eingabefeld behielt beim Öffnen den Fokus und seine Einfügemarke. Die explizite Suchaktion aktivierte erst danach das Suchfeld.
- Die Prüfung mit dem physischen Windows-Kürzel und mit den konkret verwendeten Browser- oder Desktop-Eingabefeldern steht noch aus.

## Ergänzung für 0.1.2

- Die sichtbare Scrollleiste misst im WPF-Test 5 statt 13 layoutunabhängige Pixel. Zwischen Karte und Leiste liegen 9 Pixel Abstand.
- Synthetische WPF-Ereignisse bestätigten, dass das Mausrad mehrere Zwischenpositionen durchläuft und ein Ziehen am Scrollgriff den Verlauf verschiebt. Dabei blieb das Fenster geöffnet, ohne einen Eintrag auszuwählen.

## Ergänzung für 0.1.3

- Im Windows-Testverlauf mit 70 Einträgen wurde der Scrollgriff mit der Maus gezogen und über einer Karte losgelassen. Der Verlauf scrollte und blieb offen. Erst der anschließende Kartenklick wählte einen Eintrag aus.
- Die Auswahlmarkierung des eigenen Tray-Renderers wurde mit der Aktion **Beenden** in der Vorschau geprüft. Das Hervorheben verwendet den violetten Hintergrund und die violette Kontur des App-Designs.

Für den kommerziellen Build die Bedingungen des WiX-Build-Werkzeugs prüfen. Die eingebettete .NET-Patchversion vor der Freigabe mit dem aktuellen Wartungsstand abgleichen. [WiX Open Source Maintenance Fee](https://docs.firegiant.com/wix/osmf/) · [.NET-Wartungsstand](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)
