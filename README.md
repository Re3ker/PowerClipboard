# PowerClipboard

PowerClipboard erweitert den Zwischenablageverlauf von Windows 11. Mit **Win+V** öffnest du deinen durchsuchbaren Verlauf und kannst frühere Einträge wieder kopieren oder direkt einfügen. Die App läuft im Infobereich und speichert standardmäßig bis zu 100 Einträge für die laufende Sitzung.

## Vergleich mit dem Windows-Zwischenablageverlauf

| Funktion | PowerClipboard | Windows-11-Zwischenablageverlauf |
| --- | --- | --- |
| **Verlaufslänge** | **100 Einträge** voreingestellt, bis zu **5.000** einstellbar. Zusätzlich gilt ein Gesamtlimit von 256 MiB. | 25 Einträge. Angeheftete Einträge werden beim Aufräumen übersprungen. |
| **Verlauf durchsuchen** | Suche nach Text und Dateinamen | Keine Verlaufssuche |
| **Nach einem Neustart** | Der vorhandene Verlauf bleibt auf Wunsch lokal gespeichert. Standardmäßig gilt er für die laufende Sitzung. | Angeheftete Einträge bleiben erhalten. |
| **Einträge löschen** | Einzelne Einträge, eine Mehrfachauswahl, alle Suchtreffer oder den ganzen Verlauf löschen | Einzelne Einträge oder alle nicht angehefteten Einträge löschen |
| **Aktion beim Anklicken** | Kopieren und Direkteinfügen separat einstellbar | Auswahl fügt den Eintrag direkt ein. |
| **Tastenkürzel** | **Win+V** voreingestellt, in den Einstellungen änderbar | **Win+V** |
| **Position des Verlaufs** | Am Textcursor, unten rechts am Bildschirmrand oder an der Maus. Auf Wunsch bleibt das Fenster offen und lässt sich verschieben. | Windows positioniert das Verlaufsfenster. |
| **Größe je Eintrag** | Bis zu **32 MiB** an Formatdaten | Bis zu 4 MB |
| **Formate im Verlauf** | Text, formatierte Inhalte und Bilder. Dateipfade, virtuelle Dateien und weitere kompatible Formate sind zuschaltbar. | Text, HTML und Bitmap |
| **Bild als Datei ablegen** | Kann ein Bild aus dem Verlauf als Datei im Explorer oder auf dem Desktop anbieten. | Keine eigene Funktion zum Ablegen als Datei |
| **Geräteübergreifende Synchronisierung** | Speicherung auf dem aktuellen Gerät | Optionale Synchronisierung von Text über ein Microsoft- oder Arbeitskonto |

[Microsoft-Dokumentation zum Windows-Zwischenablageverlauf](https://support.microsoft.com/de-de/windows/apps/using-the-clipboard)

## Download

Beide Pakete sind für **Windows 11 x64** und enthalten die .NET-Desktop-Laufzeit. [Aktuellen Release herunterladen](https://github.com/Re3ker/PowerClipboard/releases/latest)

- **MSI-Setup** für die Installation im aktuellen Windows-Konto und spätere Updates direkt aus der App.
- **Portables ZIP** zum Entpacken. Starte anschließend `PowerClipboard.exe`.

Windows kann beim Öffnen der heruntergeladenen Datei eine Warnung anzeigen oder den Start blockieren.

## Bedienung

- **Verlauf öffnen.** Drücke **Win+V**. Tastenkürzel und Menüposition sind einstellbar.
- **Suchen und löschen.** Das Suchsymbol öffnet die Suche nach Text und Dateinamen. Über die Eintragssymbole markierst du einzelne Einträge, über die Checkbox alle Einträge oder alle Suchtreffer. Der Papierkorb löscht die markierten Einträge.
- **Frühere Inhalte verwenden.** Klicke auf einen Eintrag, um ihn je nach Einstellung zu kopieren oder direkt einzufügen. Nach dem Direkteinfügen bleibt der Inhalt in der Zwischenablage. Falls Windows das Direkteinfügen verhindert, kannst du ihn im ursprünglichen Fenster manuell einfügen.
- **Einstellungen öffnen.** Doppelklicke auf das PowerClipboard-Symbol im Infobereich oder wähle im Kontextmenü **Einstellungen**. Dort findest du auch **Mit Windows starten**.

Die Standardposition **An der Texteingabemarke** richtet den Verlauf am Textcursor aus, sofern die Ziel-App dessen Position an Windows meldet. Sonst öffnet sich das Menü unten rechts. Beim Öffnen bleibt der Fokus im Editor. Klicke auf das Suchsymbol oder drücke das Öffnungskürzel erneut, um im Verlauf per Tastatur zu suchen.

Ein Klick außerhalb oder ein Wechsel des Vordergrundfensters schließt den Verlauf. Mit **Verlauf offen halten** kannst du ihn an der oberen Leiste verschieben und auch nach dem Einfügen weiterverwenden. Bei benutzerdefinierten Kürzeln meldet PowerClipboard erkannte Konflikte. Kürzel, die eine andere App intern verarbeitet, lassen sich über die globale Registrierung nur teilweise erkennen.

## Verlauf beim Neustart behalten

Die Anzahl der Einträge ist zwischen 1 und 5.000 einstellbar. Beim Kopieren wird nur mit dem obersten Eintrag verglichen. Derselbe Inhalt kann nach einem anderen Eintrag erneut im Verlauf erscheinen.

Aktiviere **Lokal speichern** und klicke auf **Speichern**, um auch den bereits vorhandenen Sitzungsverlauf zu sichern. Er bleibt bei Neustarts und Updates im selben Windows-Benutzerkonto erhalten. Die Einstellung ist standardmäßig aus und der Sitzungsverlauf endet dann mit dem Beenden der App.

Der gespeicherte Verlauf liegt unverschlüsselt unter `%LOCALAPPDATA%\PowerClipboard`. PowerClipboard hat keine eigene Cloud-Synchronisierung. Bei der Deinstallation bleiben Einstellungen und lokal gespeicherter Verlauf erhalten. Deaktiviere **Lokal speichern** und klicke auf **Speichern**, wenn du den gespeicherten Verlauf davor löschen möchtest.

## Zwischenablageformate

| Inhalt | Verhalten |
| --- | --- |
| Text und formatierter Text | Standardmäßig aktiv. PowerClipboard speichert verfügbare Darstellungen wie Unicode-Text, RTF, HTML und CSV in einem Eintrag. Die Ziel-App entscheidet beim Einfügen, welche Darstellung sie verwendet. |
| Bilder | Standardmäßig aktiv. Speicherbare Darstellungen wie DIB und PNG bleiben erhalten. Für kompatible Programme erzeugt PowerClipboard bei Bedarf zusätzlich eine Windows-Bitmap. |
| Dateien aus dem Explorer | Zuschaltbar. Gespeichert werden die Pfade. Die Originaldateien müssen noch erreichbar sein. Die Wiederherstellung bietet sie zum Kopieren an. |
| Virtuelle Dateien | Über **Dateien** zuschaltbar. PowerClipboard benötigt eine Gruppenbeschreibung und sämtliche dazugehörigen `FileContents`-Daten, die es als Speicherblock oder Stream auslesen kann. Die Quelle muss sie beim Kopieren bereitstellen. Bei fehlenden Daten können andere verfügbare Darstellungen desselben Eintrags erhalten bleiben. |
| Anwendungsspezifische Formate | Über **Sonstige Formate** zuschaltbar. Registrierte Formate lassen sich wiederherstellen, wenn ihre Daten eigenständig als Speicherblock oder Stream gesichert werden können. Quellabhängige Objekte und private Handles können übersprungen werden. |

PowerClipboard erfasst bis zu 32 MiB an Formatdaten pro Eintrag und hält insgesamt bis zu 256 MiB. Fehlt eine aktivierte, wiederherstellbare Darstellung, entfällt der Eintrag. Kopien, die mit einem von Windows dokumentierten Ausschluss für die Überwachung oder den Verlauf gekennzeichnet sind, werden übersprungen. [Windows-Zwischenablageformate](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats) · [Shell-Zwischenablageformate](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard)

Beim Direkteinfügen eines Bildes bietet PowerClipboard ohne erkannten Textfokus zusätzlich eine Bilddatei an. Explorer und Desktop können dadurch eine Datei anlegen. Liegt ein erkennbares Dateiformat wie JPEG, GIF oder WebP im Verlauf vor, übernimmt PowerClipboard die Bilddaten dieses Formats. Bei reinen Pixeldaten erzeugt es eine PNG-Datei. Kopierte Dateien bleiben Dateieinträge.

## Updates

**Von v0.1.6 auf v0.1.7.** Aktiviere in v0.1.6 bei Bedarf **Lokal speichern**, klicke auf **Speichern** und schließe die App über **Beenden** im Tray-Menü. Lade v0.1.7 anschließend einmal manuell herunter und starte sie im selben Windows-Benutzerkonto. [Release v0.1.7](https://github.com/Re3ker/PowerClipboard/releases/tag/v0.1.7)

**Ab v0.1.7.** PowerClipboard prüft im Hintergrund stabile GitHub-Releases. In den Einstellungen kannst du die automatische Prüfung ausschalten oder eine Prüfung sofort starten. Die MSI-Ausgabe kann ein verfügbares Update nach deiner Bestätigung installieren und PowerClipboard neu starten. Vor der Installation prüfen die App und der Update-Helfer die separate Update-Signatur und die SHA-256-Prüfsumme des MSI. Die portable Ausgabe öffnet den Download des neuen ZIPs.

## Setup und portables ZIP bauen

Der Build benötigt das .NET 10 SDK, PowerShell 7 und WiX 6 unter Windows.

```powershell
dotnet tool install wix --tool-path artifacts/tools/wix --version 6.0.2
.\installer\Build-Installer.ps1 -Version 0.1.7
```

Für eine vorhandene WiX-Installation kannst du `-WixPath` angeben. Mit `-RuntimeVersion` legst du die .NET-10-Patchversion fest. Unter `artifacts\release` liegen Setup, portables ZIP und beide SHA-256-Prüfsummen. Die Hinweise der mitgelieferten .NET-Pakete liegen unter `Licenses`.

Für direkte Updates genügt ein kostenloser, eigener Update-Schlüssel. Lege ihn einmal mit `.\installer\New-UpdateSigningKey.ps1` an. Windows speichert den privaten Schlüssel für das aktuelle Benutzerkonto. Für einen lokalen Build mit Update-Signatur übergib `-UpdateSigningKeyName 'PowerClipboard Release Updates'`. Verwende für Folgereleases denselben Schlüssel. Bei Verlust des Windows-Profils oder einem Schlüsselwechsel benötigen bestehende Nutzer einmal ein manuelles Setup.

`installer/Publish-Release.ps1` baut aus einem gepushten stabilen Tag mit diesem Schlüssel und veröffentlicht den GitHub-Entwurf nach dem Abgleich der Upload-Prüfsummen. Über `-NotesPath` gibst du die Release-Notizen an. Authenticode-Signierung bleibt über `-SigningCertificateThumbprint` und bei Bedarf `-SignToolPath` verfügbar.

[Abnahme auf Windows 11](installer/ABNAHME.md)
