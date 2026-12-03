# PowerClipboard

PowerClipboard extends the Windows 11 clipboard history. Press **Win+V** to search previous entries and copy or paste them again. The app runs in the system tray and keeps up to 100 entries for the current session by default.

## Comparison with Windows clipboard history

| Feature | PowerClipboard | Windows 11 clipboard history |
| --- | --- | --- |
| **History length** | **100 entries** by default, configurable up to **5,000**. A 256 MiB total limit also applies. | 25 entries. Pinned items are kept when Windows makes room for new entries. |
| **Search** | Search text and file names | No history search |
| **After a restart** | Optionally save the current history locally. Session-only history is the default. | Pinned items are retained. |
| **Delete entries** | Delete individual entries, a selection, all search results, or the full history | Delete individual or all unpinned items |
| **Action on selection** | Configure copying and direct paste separately | Paste the selected entry |
| **Keyboard shortcut** | **Win+V** by default, configurable in settings | **Win+V** |
| **History placement** | Choose the text cursor, bottom-right corner, or mouse pointer. You can also keep the window open and move it. | Windows positions the history window. |
| **Size per item** | Up to **32 MiB** of format data | Up to 4 MB |
| **Supported formats** | Text, rich content, and images. Enable file paths, virtual files, and other compatible formats in settings. | Text, HTML, and bitmap |
| **Paste an image as a file** | Can offer a history image as a file in File Explorer or on the desktop | No dedicated action to save a history item as a file |
| **Cross-device sync** | Storage on the current device | Optional text sync through a Microsoft or work account |

[Microsoft documentation for Windows clipboard history](https://support.microsoft.com/en-us/windows/apps/using-the-clipboard)

## Download

Both packages target **Windows 11 x64** and include the .NET Desktop Runtime. [Download the latest stable release](https://github.com/Re3ker/PowerClipboard/releases/latest)

- **MSI setup** installs the app for the current Windows account and supports in-app updates. Interactive setup offers a desktop shortcut, selected by default. The completion screen lets you launch the app.
- **Portable ZIP** runs after extraction. Open `PowerClipboard.exe` to start.

Windows security settings determine whether opening the download displays a warning or is blocked.

## Getting started

- **Open history.** Press **Win+V**. You can change the shortcut and menu position in settings.
- **Find and delete entries.** Use the search icon to find text or file names. Mark individual entries using their icons or use the checkbox to mark every entry or search result. The trash button deletes the marked entries.
- **Reuse content.** Select an entry to copy it or paste it directly, depending on your settings. With **Copy to clipboard** off, direct paste restores the previous clipboard content. If PowerClipboard can't safely preserve that content, it leaves the clipboard unchanged and skips the paste. With copying enabled, you can paste manually if Windows prevents direct paste.
- **Open settings.** Double-click the system tray icon or choose **Settings** from its menu. You can also enable **Start with Windows** here.
- **Change the display language.** Choose **English** or **Deutsch** under **Settings → Windows → Language**, then select **Save**. English is the default. The settings and tray menu switch immediately, and the history opens in the chosen language.

With **At the text cursor**, the history opens near the caret when the target app reports its position to Windows. Otherwise, it opens in the bottom-right corner. The editor keeps focus until you click the search button or press the shortcut again to focus search.

Clicking outside the history or switching foreground windows closes it. Enable **Keep history open** to move it by its top bar and keep using it after pasting. PowerClipboard warns when Windows reports a shortcut conflict. Shortcuts handled internally by another app may be detected only in part.

## Keeping history after a restart

The history limit is configurable from 1 to 5,000 entries. PowerClipboard compares a new copy with the newest entry. The same content can appear again after a different entry.

Enable **Save locally** and select **Save** to keep your existing session history across restarts and updates in the same Windows account. The option is off by default. Session-only history ends when you exit PowerClipboard.

Saved history is stored unencrypted in `%LOCALAPPDATA%\PowerClipboard`. Settings and saved history are kept when you uninstall the app. To remove the saved history before uninstalling, turn off **Save locally** and select **Save**.

## Clipboard formats

| Content | Behavior |
| --- | --- |
| Text and rich text | Enabled by default. Available representations such as Unicode text, RTF, HTML, and CSV are stored in one entry. The target app decides which representation to use. |
| Images | Enabled by default. PowerClipboard keeps supported representations such as DIB and PNG and can provide a Windows bitmap for compatible apps. |
| Files from File Explorer | Enable **Files** to record their paths. The original files must still be available. Restored paths are offered for copying. |
| Virtual files | Enable **Files** to capture virtual files. The source must provide a file group descriptor and all matching `FileContents` data as readable memory blocks or streams. When data is missing, PowerClipboard can keep other available representations. |
| App-specific formats | Enable **Other formats** to restore registered formats that can be saved independently as memory blocks or streams. Source-dependent objects and private handles may be skipped. |

PowerClipboard captures up to 32 MiB of format data per entry and keeps up to 256 MiB total. An entry needs at least one enabled, restorable representation. The app also honors Windows clipboard exclusions for monitoring and history. [Windows clipboard formats](https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats) · [Shell clipboard formats](https://learn.microsoft.com/en-us/windows/win32/shell/clipboard)

When you paste a history image without a detected text field, PowerClipboard can offer it as a file. File Explorer and the desktop can then create the file. If the entry contains recognizable image data such as JPEG, GIF, or WebP, PowerClipboard uses that format. For raw pixels it creates a PNG. Files copied from Explorer remain file entries.

## Updates

**From v0.1.6 to v0.1.7.** To keep existing entries, enable **Lokal speichern** in v0.1.6, choose **Speichern**, and select **Beenden** from the tray menu. Download v0.1.7 manually and start it under the same Windows account. [Release v0.1.7](https://github.com/Re3ker/PowerClipboard/releases/tag/v0.1.7)

**From v0.1.7 onward.** The app checks stable GitHub releases in the background. You can turn off automatic checks or check right away in settings. The MSI installation can install an update after you confirm and then restart the app. The app and the update helper both verify the detached update signature and the MSI SHA-256 checksum. The portable app opens the new ZIP download.

## Building the MSI and portable ZIP

On Windows, use the .NET 10 SDK, PowerShell 7, and WiX 6.

```powershell
dotnet tool install wix --tool-path artifacts/tools/wix --version 6.0.2
.\installer\Build-Installer.ps1 -Version 0.1.10
```

Use `-WixPath` to point to an existing WiX installation and `-RuntimeVersion` to select the .NET 10 patch release. The setup, ZIP, and their SHA-256 checksum files are written to `artifacts\release`. The packaged .NET notices are under `Licenses`.

To build a package with a detached update signature, create an update key once with `.\installer\New-UpdateSigningKey.ps1`. Windows keeps the private key in the current user's key store. Pass `-UpdateSigningKeyName 'PowerClipboard Release Updates'` to use the key for local builds. Use the same key for later releases. If the Windows profile is lost or the key changes, existing users need to install a new setup manually once.

`installer/Publish-Release.ps1` builds from a pushed stable tag using the update key. It publishes the GitHub draft after verifying upload checksums. Supply release notes with `-NotesPath`. Optional Authenticode signing is available with `-SigningCertificateThumbprint` and `-SignToolPath`.

[Windows 11 acceptance testing](installer/ACCEPTANCE.md)
