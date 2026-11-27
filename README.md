# PowerClipboard

PowerClipboard ist ein lokaler Zwischenablageverlauf für Windows 11. Die App startet im Infobereich. Mit `Win+V` öffnest du den Verlauf. Die Einstellungen findest du per Doppelklick auf das Tray-Icon oder über dessen Kontextmenü.

## Installation

Der x64-Installer installiert PowerClipboard für das aktuelle Windows-Konto und bringt die .NET-Desktop-Laufzeit mit. Die Option **Mit Windows starten** findest du in den Einstellungen. Beende PowerClipboard über das Tray, bevor du eine laufende Installation aktualisierst oder entfernst.

Beim Deinstallieren bleiben die Einstellungen und ein optional gespeicherter Verlauf in `%LOCALAPPDATA%\PowerClipboard` erhalten. Deaktiviere **Lokal speichern** und speichere die Einstellung, wenn du den gespeicherten Verlauf vor der Deinstallation löschen möchtest.

## Zwischenablageformate

| Inhalt | Verhalten |
| --- | --- |
| Text und formatierter Text | Standardmäßig aktiv. PowerClipboard speichert verfügbare Darstellungen wie Unicode-Text, RTF, HTML und CSV in einem Eintrag. Die Ziel-App entscheidet beim Einfügen, welche Darstellung sie verwendet. |
| Bilder | Standardmäßig aktiv. Speicherbare Darstellungen wie DIB und PNG bleiben erhalten. Für kompatible Programme erzeugt PowerClipboard bei Bedarf zusätzlich eine Windows-Bitmap. |
| Dateien aus dem Explorer | Zuschaltbar. Gespeichert werden die Pfade. Die Originaldateien müssen noch erreichbar sein. Die Wiederherstellung bietet sie zum Kopieren an. |
| Virtuelle Dateien | Über **Dateien** zuschaltbar. PowerClipboard benötigt eine Gruppenbeschreibung und sämtliche dazugehörigen `FileContents`-Daten, die es als Speicherblock oder Stream auslesen kann. Die Quelle muss sie beim Kopieren bereitstellen. Bei fehlenden Daten können andere verfügbare Darstellungen desselben Eintrags erhalten bleiben. |
| Anwendungsspezifische Formate | Über **Sonstige Formate** zuschaltbar. Registrierte Formate lassen sich wiederherstellen, wenn ihre Daten eigenständig als Speicherblock oder Stream gesichert werden können. Quellabhängige Objekte und private Handles können übersprungen werden. |

PowerClipboard erfasst bis zu 32 MiB an Formatdaten pro Eintrag und hält insgesamt bis zu 256 MiB. Fehlt eine aktivierte, wiederherstellbare Darstellung, entfällt der Eintrag. Kopien, die mit einem von Windows dokumentierten Ausschluss für die Überwachung oder den Verlauf gekennzeichnet sind, werden übersprungen. [Windows-Zwischenablageformate](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats) · [Shell-Zwischenablageformate](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard)

Die Suche erfasst Text und Dateinamen. Nach dem Direkteinfügen bleibt der ausgewählte Inhalt in der Zwischenablage. Wenn Windows das Einfügen ins ursprüngliche Fenster verhindert, kannst du den Inhalt dort manuell einfügen. Bei benutzerdefinierten Kürzeln meldet die App erkannte Konflikte. Kürzel, die eine andere App intern verarbeitet, lassen sich über die globale Registrierung nur teilweise erkennen.

Beim Direkteinfügen eines Bildes bietet PowerClipboard ohne erkannten Textfokus zusätzlich eine Bilddatei an. Explorer und Desktop können dadurch eine Datei anlegen. Liegt ein erkennbares Dateiformat wie JPEG, GIF oder WebP im Verlauf vor, übernimmt PowerClipboard die Bilddaten dieses Formats. Bei reinen Pixeldaten erzeugt es eine PNG-Datei. Kopierte Dateien bleiben Dateieinträge.

Die Standardposition **An der Texteingabemarke** richtet den Verlauf am Cursor aus, sofern die Ziel-App dessen Position an Windows meldet. Sonst öffnet sich das Menü unten rechts. Beim Öffnen bleibt der Fokus im Editor. Klicke auf die Suche oder drücke das Öffnungskürzel erneut, um im Verlauf per Tastatur zu suchen.

Ein Klick außerhalb oder ein Wechsel des Vordergrundfensters schließt den Verlauf. Mit **Verlauf offen halten** kannst du ihn an der Kopfzeile verschieben und auch nach dem Einfügen weiterverwenden. Beim Kopieren wird nur mit dem obersten Verlaufseintrag verglichen. Derselbe Inhalt kann nach einem anderen Eintrag erneut im Verlauf erscheinen.

Mit **Lokal speichern** schreibt PowerClipboard den Verlauf unverschlüsselt in das Windows-Benutzerprofil. Die Einstellung ist standardmäßig aus. PowerClipboard hat keine eigene Cloud-Synchronisierung.

## Installer bauen

Mit dem .NET 10 SDK, PowerShell 7 und WiX 6 unter Windows ausführen:

```powershell
dotnet tool install wix --tool-path artifacts/tools/wix --version 6.0.2
.\installer\Build-Installer.ps1 -Version 0.1.0
```

Für eine vorhandene WiX-Installation kannst du `-WixPath` angeben. Mit `-RuntimeVersion` legst du bei Bedarf eine andere .NET-10-Patchversion fest. Unter `artifacts\release` liegen das MSI und seine SHA-256-Prüfsumme. Der Installationsordner enthält unter `Licenses` die Hinweise aus den mitgelieferten .NET-Paketen.

[Abnahme auf Windows 11](installer/ABNAHME.md)
