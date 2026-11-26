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
            ForeColor = System.Drawing.Color.FromArgb(244, 239, 250),
            Renderer = new Forms.ToolStripProfessionalRenderer(new TrayColors()) { RoundedEdges = false },
            ShowImageMargin = false
        };
        trayMenu.Items.Add("Verlauf öffnen", null, (_, _) => Dispatcher.BeginInvoke(() => _ = OpenHistory(0, 0)));
        trayMenu.Items.Add("Einstellungen", null, (_, _) => Dispatcher.BeginInvoke(ShowSettings));
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("Beenden", null, (_, _) => Dispatcher.BeginInvoke(() => Shutdown()));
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
        if (closing || applyingPaste || opening || popup is not null)
            return;
        opening = true;
        try
        {
            var target = PasteTarget.Capture(foreground);
            var caret = Options.Position == MenuPosition.Input ? target?.Caret() : null;
            var field = target is null ? null : await target.FindField();
            if (closing || foreground != 0 && WindowsNative.GetForegroundWindow() != foreground)
                return;
            var placement = MenuPlacement.Capture(Options.Position, foreground, caret ?? field?.Anchor);
            var menu = new ClipboardPopup(history!, placement, Options.CopyOnSelect || Options.PasteOnSelect,
                Options.Hotkey.Label, ShowSettings);
            popup = menu;
            menu.Closed += (_, _) => popup = null;
            menu.EntrySelected += entry => SelectEntry(menu, entry, target, field, triggerKey);
            menu.Show();
            menu.Activate();
        }
        finally { opening = false; }
    }

    private async void SelectEntry(ClipboardPopup menu, ClipEntry entry, PasteTarget? target,
        PasteTarget.AccessibleField? field, uint triggerKey)
    {
        if (!(Options.CopyOnSelect || Options.PasteOnSelect))
            return;
        try
        {
            ClipboardFormats.Replay(entry);
            history!.MarkReplayed(entry);
        }
        catch (ExternalException)
        {
            menu.ShowError("Die Zwischenablage ist belegt. Versuche es erneut.");
            return;
        }

        bool autoPaste = Options.PasteOnSelect && menu.IsActive && target is not null;
        if (autoPaste)
        {
            menu.BeginSelection();
            WindowsNative.SetForegroundWindow(target!.Window);
        }
        menu.Close();
        if (!autoPaste)
            return;

        applyingPaste = true;
        try
        {
            await Task.Yield();
            for (int attempt = 0; attempt < 24 && !closing; attempt++)
            {
                if (WindowsNative.GetForegroundWindow() != target!.Window)
                    return;
                if (target.HasFocus() && WindowsNative.GetModifiers() == Modifiers.None &&
                    (triggerKey == 0 || !WindowsNative.IsKeyDown((int)triggerKey)))
                {
                    if (field is not null)
                    {
                        var current = await target.FindField();
                        if (current is null || !field.Identity.SequenceEqual(current.Identity))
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

    private sealed class TrayColors : Forms.ProfessionalColorTable
    {
        public override System.Drawing.Color ToolStripDropDownBackground => System.Drawing.Color.FromArgb(31, 27, 39);
        public override System.Drawing.Color MenuItemSelected => System.Drawing.Color.FromArgb(53, 41, 69);
        public override System.Drawing.Color MenuItemBorder => System.Drawing.Color.FromArgb(113, 86, 151);
        public override System.Drawing.Color MenuBorder => MenuItemSelected;
        public override System.Drawing.Color SeparatorDark => MenuItemSelected;
        public override System.Drawing.Color SeparatorLight => ToolStripDropDownBackground;
    }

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
