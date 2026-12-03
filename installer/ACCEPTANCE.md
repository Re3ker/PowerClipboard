# Windows 11 acceptance testing

Run the checks against the installer that will ship. Record the version, SHA-256 checksum, Windows build, apps tested, and results. Use sample content and a test account on a clean Windows 11 system without the .NET Desktop Runtime installed.

| Check | Expected behavior |
| --- | --- |
| Installation | The installer runs under a standard user account. The Start menu shortcut starts the app in the system tray. Double-clicking the tray icon and choosing **Settings** from its menu both open settings. |
| Setup choices | On a fresh interactive install, the desktop shortcut checkbox is selected by default. Test installation with it selected and cleared. The success screen remains until **Finish**. Check **Launch PowerClipboard now** and confirm the tray icon appears. Uninstall removes the desktop shortcut created by setup. |
| Windows shortcuts | While PowerClipboard is running, `Win+V` opens its history once. `Win+.` and pressing the Windows key by itself work as usual. After changing to a different shortcut or exiting the app, `Win+V` opens Windows clipboard history again. |
| Custom shortcuts | An available shortcut opens history. A detected conflict shows a warning. Cancelling keeps the previous shortcut active. |
| Direct paste | In Notepad, a browser text field, and Office, copy two different items. Open history with `Win+V` and select the older one. It appears in the original field and remains on the clipboard. If the original field can't receive input, the item is available for manual paste. |
| Direct paste without copying | Put `ABC` on the clipboard and select an older entry `Baum` with **Copy to clipboard** off and **Paste directly** on. Confirm the target receives `Baum` while the clipboard returns to `ABC`. Repeat with an empty clipboard and verify a new copy during paste takes precedence. |
| Position and focus | Move the caret to several points in a single text field and open history each time. The window follows the caret, which stays visible in the field. Clicking search or pressing the shortcut again focuses search. Test all three positions on two monitors with different scaling settings. |
| Scrolling | Open a history long enough to scroll. The mouse wheel scrolls smoothly. Dragging, releasing, and clicking the scrollbar track keep the history open without selecting an entry. |
| Session and restart | With the default settings, entries from the previous session are gone after restarting the app. With **Save locally** enabled, entries and their order survive app and Windows restarts. Disabling the option removes the saved history. |
| Formats | Restore Unicode text, RTF, an image, and a File Explorer path with **Files** enabled. For virtual files, use a supported source such as classic Outlook with sample attachments. Confirm that all files can be restored and that plain text is available if the original format is incomplete. |
| Language | With fresh settings or an older settings file without a language preference, the app starts in English. Set **Settings → Windows → Language** to **Deutsch**, then save. Check the settings, history, tray menu, and update messages. Verify that the choice survives restart and that English can be restored. |
| Startup | Enable **Start with Windows** and sign in again. PowerClipboard appears in the tray. Disable the setting, sign in again, and confirm the app stays closed. |
| Uninstall | Exit PowerClipboard from the tray. Uninstall it and check that the program files, Start menu shortcut, and the startup entry owned by that installation are removed. Settings and any saved history remain. `Win+V` opens Windows clipboard history again. |

## Local results for 0.1.0

- **Windows 11, build 26300.** The x64 MSI was installed in a separate user folder, launched, and uninstalled. The app loaded the bundled CLR from that folder and started in the tray. The Start menu shortcut and .NET license notices were present. Uninstall removed the test installation, the shortcut, and the startup entry for that installation.
- **Separate test processes.** Session-only history was empty after restart. Saved history retained the entries and their order. Turning off local storage removed the saved copy.
- **Synthetic OLE formats.** Two indexed file streams of three and zero bytes and a registered custom format were restored byte for byte. For an incomplete virtual file group, the supplied plain text was still available.
- **Windows shortcuts.** The Windows API confirmed that the `Win+V` hook could be applied and released when changing to another shortcut. Physical key input on the desktop remained untested.
- **Outstanding checks.** Clean Windows without the runtime, `Win+V` and `Win+.` on the desktop, direct paste in a browser and Office, mixed monitor scaling, real virtual file sources, and signing in with startup enabled and disabled.

## Additional results for 0.1.1

- The MSI was installed, launched, and uninstalled again. The app started in the tray with the bundled runtime, and uninstall removed the owned startup entry.
- Tests covered multiple caret positions in the same field, the screen-corner fallback, and caret detection through UI Automation in a WPF text field. A native input field retained focus and its caret when history opened. An explicit search action then focused the search field.
- Physical Windows shortcut input and the actual browser and desktop input fields still needed testing.

## Additional results for 0.1.2

- In the WPF test, the visible scrollbar measured 5 device-independent pixels instead of 13, with 9 pixels between the history cards and the bar.
- Synthetic WPF events confirmed that wheel scrolling passed through intermediate positions and dragging the thumb scrolled the history. The window stayed open and selected no entry.

## Additional results for 0.1.3

- With 70 test entries on Windows, the scrollbar thumb was dragged and released over a card. The history scrolled and stayed open. A subsequent click on the card selected the entry.
- The custom tray renderer was previewed with **Exit** highlighted. The highlight used the app theme's purple background and outline.

Review the WiX terms for commercial builds and check the bundled .NET patch level before release. [WiX Open Source Maintenance Fee](https://docs.firegiant.com/wix/osmf/) · [.NET release support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support)
