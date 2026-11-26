using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace PowerClipboard;

public partial class App : Application
{
    private Mutex? instance;
    private HwndSource? messages;
    private ShortcutService? shortcuts;
    private ClipboardListener? clipboard;
    private History? history;
    private Forms.NotifyIcon? tray;
    private Forms.ContextMenuStrip? trayMenu;
    private System.Drawing.Icon? trayIcon;
    private MainWindow? settingsWindow;
    private ClipboardPopup? popup;
    private bool opening;
    private bool applyingPaste;
    private bool closing;
    internal Settings Options { get; private set; } = new();
    internal string? StartupIssue { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--remove-autostart"])
        {
            Settings.RemoveOwnedAutoStart();
            Shutdown();
            return;
        }
        instance = new Mutex(false, @"Local\PowerClipboard", out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        Options = Settings.Load();
        history = new History(Options);
        messages = new HwndSource(new HwndSourceParameters("PowerClipboard Messages")
        {
            ParentWindow = new nint(-3)
        });
        shortcuts = new ShortcutService(messages, (window, key) => _ = OpenHistory(window, key));
        if (!shortcuts.TryApply(Options.Hotkey, Options.Hotkey == Shortcut.WinV || Options.OverrideHotkey, out int error))
            StartupIssue = $"Das gespeicherte Tastenkürzel ist gerade nicht verfügbar (Windows-Fehler {error}).";
        try { clipboard = new ClipboardListener(messages, () => Options, history.Add); }
        catch (Win32Exception failure) { StartupIssue = $"Die Zwischenablage kann nicht überwacht werden (Windows-Fehler {failure.NativeErrorCode})."; }
        CreateTray();
        SystemEvents.SessionEnding += OnSessionEnding;
    }

    private void CreateTray()
    {
        using var stream = GetResourceStream(new Uri("/PowerClipboard;component/Assets/PowerClipboard.ico", UriKind.Relative)).Stream;
        using var icon = new System.Drawing.Icon(stream);
        trayIcon = (System.Drawing.Icon)icon.Clone();
        trayMenu = new Forms.ContextMenuStrip
        {
            BackColor = TrayMenuRenderer.SurfaceColor,
            ForeColor = TrayMenuRenderer.TextColor,
            Renderer = new TrayMenuRenderer(),
            Padding = new Forms.Padding(4),
            ShowImageMargin = false
        };
        trayMenu.Items.Add("Verlauf öffnen", null, (_, _) => Dispatcher.BeginInvoke(() => _ = OpenHistory(0, 0)));
        trayMenu.Items.Add("Einstellungen", null, (_, _) => Dispatcher.BeginInvoke(ShowSettings));
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("Beenden", null, (_, _) => Dispatcher.BeginInvoke(() => Shutdown()));
        foreach (var item in trayMenu.Items.OfType<Forms.ToolStripMenuItem>())
            item.Padding = new Forms.Padding(8, 3, 8, 3);
        tray = new Forms.NotifyIcon { Text = "PowerClipboard", Icon = trayIcon, ContextMenuStrip = trayMenu, Visible = true };
        tray.MouseDoubleClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
                Dispatcher.BeginInvoke(ShowSettings);
        };
    }

    private void ShowSettings()
    {
        if (closing) return;
        popup?.Close();
        if (settingsWindow is null)
        {
            var window = new MainWindow(this);
            window.Closed += (_, _) => settingsWindow = null;
            settingsWindow = window;
            window.Show();
        }
        if (settingsWindow.WindowState == WindowState.Minimized)
            settingsWindow.WindowState = WindowState.Normal;
        settingsWindow.Activate();
    }

    private async Task OpenHistory(nint foreground, uint triggerKey)
    {
        if (closing || applyingPaste || opening)
            return;
        if (popup is { } existing)
        {
            if (triggerKey == 0)
                return;
            if (existing.SourceWindow == foreground || new WindowInteropHelper(existing).Handle == foreground)
            {
                existing.FocusSearch();
                return;
            }
            existing.Close();
        }
        opening = true;
        try
        {
            var target = PasteTarget.Capture(foreground);
            var caret = Options.Position == MenuPosition.Caret ? target?.Caret() : null;
            bool locateCaret = Options.Position == MenuPosition.Caret && caret is null;
            var field = target is not null && (locateCaret || Options.PasteOnSelect)
                ? await target.FindField(locateCaret)
                : null;
            if (closing || foreground != 0 && WindowsNative.GetForegroundWindow() != foreground)
                return;
            var placement = MenuPlacement.Capture(Options.Position, foreground, caret ?? field?.Caret);
            var menu = new ClipboardPopup(history!, placement, Options.CopyOnSelect || Options.PasteOnSelect,
                Options.Hotkey.Label, ShowSettings, foreground);
            bool sourceHasTextFocus = target?.HasTextFocus(field) == true;
            popup = menu;
            menu.Closed += (_, _) => popup = null;
            menu.EntrySelected += entry => SelectEntry(menu, entry, target, field, triggerKey, sourceHasTextFocus);
            menu.Show();
        }
        finally { opening = false; }
    }

    private async void SelectEntry(ClipboardPopup menu, ClipEntry entry, PasteTarget? target,
        PasteTarget.AccessibleField? field, uint triggerKey, bool sourceHasTextFocus)
    {
        if (applyingPaste || !(Options.CopyOnSelect || Options.PasteOnSelect))
            return;
        applyingPaste = true;
        try
        {
            ClipFormat[]? imageFile = null;
            if (entry.Kind == ClipKind.Image && !sourceHasTextFocus && Options.PasteOnSelect && target is not null &&
                (target.HasFocus() || menu.CanRestoreSourceFocus) && !target.HasTextFocus(field))
            {
                imageFile = await Task.Run(() => ClipboardFormats.ImageFile(entry));
                if (closing || popup != menu)
                    return;
                if (!Options.PasteOnSelect || !(target.HasFocus() || menu.CanRestoreSourceFocus))
                    imageFile = null;
            }

            try
            {
                ClipboardFormats.Replay(entry, imageFile);
                history!.MarkReplayed(entry);
            }
            catch (ExternalException)
            {
                menu.ShowError("Die Zwischenablage ist belegt. Versuche es erneut.");
                return;
            }

            if (!Options.PasteOnSelect || target is null)
            {
                menu.Close();
                return;
            }

            // The popup only takes focus when the user explicitly opens the search.
            if (menu.CanRestoreSourceFocus)
                WindowsNative.SetForegroundWindow(target.Window);
            menu.Close();

            await Task.Yield();
            for (int attempt = 0; attempt < 24 && !closing; attempt++)
            {
                var foreground = WindowsNative.GetForegroundWindow();
                if (foreground != 0 && foreground != target.Window)
                    return;
                if (target.HasFocus() && WindowsNative.GetModifiers() == Modifiers.None &&
                    (triggerKey == 0 || !WindowsNative.IsKeyDown((int)triggerKey)))
                {
                    if (imageFile is not null || field is { IsTextField: true, Identity: not null })
                    {
                        var current = await target.FindField();
                        if (imageFile is not null && target.HasTextFocus(current))
                            return;
                        if (field is { IsTextField: true, Identity: { } identity } &&
                            current?.Identity is { } focusedIdentity && !identity.SequenceEqual(focusedIdentity))
                            return;
                    }
                    if (!closing && target.HasFocus() && ClipboardFormats.IsReplayCurrent() &&
                        WindowsNative.GetModifiers() == Modifiers.None)
                        WindowsNative.SendPaste();
                    return;
                }
                await Task.Delay(25);
            }
        }
        finally { applyingPaste = false; }
    }

    internal string? SaveOptions(Settings value, bool autoStart)
    {
        bool oldAutoStart = Settings.IsAutoStartEnabled();
        try
        {
            if (oldAutoStart != autoStart)
                Settings.SetAutoStart(autoStart);
            value.Save();
            history!.Apply(value);
            Options = value;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            try
            {
                if (oldAutoStart != autoStart) Settings.SetAutoStart(oldAutoStart);
                Options.Save();
            }
            catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            return "Die Einstellungen konnten nicht vollständig gespeichert werden.";
        }
    }

    internal bool SetShortcut(Shortcut value, bool intercept, out string? issue)
    {
        if (!shortcuts!.TryApply(value, intercept, out int error))
        {
            issue = error == WindowsNative.HotkeyAlreadyRegistered ? "belegt" : $"Windows-Fehler {error}";
            return false;
        }
        var changed = Options with { Hotkey = value, OverrideHotkey = intercept && value != Shortcut.WinV };
        try { changed.Save(); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            shortcuts.TryApply(Options.Hotkey, Options.Hotkey == Shortcut.WinV || Options.OverrideHotkey, out _);
            issue = "Speichern fehlgeschlagen";
            return false;
        }
        Options = changed;
        StartupIssue = null;
        issue = null;
        return true;
    }

    private void OnSessionEnding(object? sender, Microsoft.Win32.SessionEndingEventArgs e) =>
        Dispatcher.BeginInvoke(() => Shutdown());

    protected override void OnExit(ExitEventArgs e)
    {
        closing = true;
        SystemEvents.SessionEnding -= OnSessionEnding;
        if (tray is not null) tray.Visible = false;
        tray?.Dispose();
        trayMenu?.Dispose();
        trayIcon?.Dispose();
        shortcuts?.Dispose();
        clipboard?.Dispose();
        ClipboardFormats.FlushReplay();
        history?.Flush();
        messages?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
