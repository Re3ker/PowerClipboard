using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace PowerClipboard;

public partial class MainWindow : Window
{
    private sealed record KeyChoice(uint Code, string Name);
    private readonly App app;

    internal MainWindow(App app)
    {
        this.app = app;
        InitializeComponent();
        SourceInitialized += (_, _) => WindowsNative.ApplyDarkFrame(new WindowInteropHelper(this).Handle, compact: false);
        ShortcutKey.ItemsSource = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"
            .Select(key => new KeyChoice(key, key.ToString()))
            .Concat(Enumerable.Range(1, 11).Select(key => new KeyChoice((uint)(0x6F + key), $"F{key}"))).ToArray();
        var value = app.Options;
        HistoryLimit.Text = value.HistoryLimit.ToString();
        PersistHistory.IsChecked = value.PersistHistory;
        KeepHistoryOpen.IsChecked = value.KeepHistoryOpen;
        CopyOnSelect.IsChecked = value.CopyOnSelect;
        PasteOnSelect.IsChecked = value.PasteOnSelect;
        TextFormat.IsChecked = value.Text;
        ImageFormat.IsChecked = value.Images;
        RichTextFormat.IsChecked = value.RichText;
        FileFormat.IsChecked = value.Files;
        OtherFormat.IsChecked = value.Other;
        AutoStart.IsChecked = Settings.IsAutoStartEnabled();
        Position.SelectedIndex = (int)value.Position;
        ShowShortcut(value.Hotkey);
        ActiveShortcut.Text = value.Hotkey.Label;
        Status.Text = app.StartupIssue ?? "";
    }

    private void ShowShortcut(Shortcut value)
    {
        WindowsModifier.IsChecked = value.Modifiers.HasFlag(Modifiers.Windows);
        ControlModifier.IsChecked = value.Modifiers.HasFlag(Modifiers.Control);
        AltModifier.IsChecked = value.Modifiers.HasFlag(Modifiers.Alt);
        ShiftModifier.IsChecked = value.Modifiers.HasFlag(Modifiers.Shift);
        ShortcutKey.SelectedItem = ((IEnumerable<KeyChoice>)ShortcutKey.ItemsSource)
            .FirstOrDefault(choice => choice.Code == value.Key);
    }

    private void ResetShortcut(object sender, RoutedEventArgs e) => ShowShortcut(Shortcut.WinV);

    private void Save(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(HistoryLimit.Text, out int limit) || limit < 1 || limit > Settings.MaxLimit)
        {
            Status.Text = $"Gib eine Verlaufslänge von 1 bis {Settings.MaxLimit} ein.";
            HistoryLimit.Focus();
            return;
        }

        var modifiers = Modifiers.None;
        if (WindowsModifier.IsChecked == true) modifiers |= Modifiers.Windows;
        if (ControlModifier.IsChecked == true) modifiers |= Modifiers.Control;
        if (AltModifier.IsChecked == true) modifiers |= Modifiers.Alt;
        if (ShiftModifier.IsChecked == true) modifiers |= Modifiers.Shift;
        var shortcut = new Shortcut(modifiers, (ShortcutKey.SelectedItem as KeyChoice)?.Code ?? 0);
        if (!shortcut.IsSupported)
        {
            Status.Text = "Wähle eine Taste mit Win, Strg oder Alt. Strg + V und Win + L bleiben reserviert.";
            return;
        }

        if ((shortcut != app.Options.Hotkey || app.StartupIssue is not null) && !ChangeShortcut(shortcut))
            return;

        var value = app.Options with
        {
            HistoryLimit = limit,
            PersistHistory = PersistHistory.IsChecked == true,
            KeepHistoryOpen = KeepHistoryOpen.IsChecked == true,
            CopyOnSelect = CopyOnSelect.IsChecked == true,
            PasteOnSelect = PasteOnSelect.IsChecked == true,
            Text = TextFormat.IsChecked == true,
            Images = ImageFormat.IsChecked == true,
            RichText = RichTextFormat.IsChecked == true,
            Files = FileFormat.IsChecked == true,
            Other = OtherFormat.IsChecked == true,
            Position = (MenuPosition)Position.SelectedIndex
        };
        Status.Text = app.SaveOptions(value, AutoStart.IsChecked == true) ?? "Einstellungen gespeichert";
        ActiveShortcut.Text = app.Options.Hotkey.Label;
    }

    private bool ChangeShortcut(Shortcut shortcut)
    {
        bool builtIn = shortcut == Shortcut.WinV;
        var modifiers = shortcut.Modifiers;
        bool likelyConflict = !builtIn && (modifiers.HasFlag(Modifiers.Windows) ||
            modifiers == Modifiers.Control && "ACFNSXZ".Contains((char)shortcut.Key) ||
            modifiers == Modifiers.Alt && shortcut.Key == 0x73);
        if (!likelyConflict)
        {
            if (app.SetShortcut(shortcut, builtIn, out var error))
                return true;
            if (error != "belegt")
            {
                Status.Text = $"Das Kürzel konnte nicht aktiviert werden. {error}";
                return false;
            }
        }

        string message = likelyConflict
            ? $"{shortcut.Label} kann in Windows oder anderen Apps bereits eine Funktion haben. Soll PowerClipboard die Kombination übernehmen?"
            : $"Windows meldet, dass {shortcut.Label} bereits belegt ist. Soll PowerClipboard die Kombination übernehmen?";
        if (MessageBox.Show(this, message, "Tastenkürzel übernehmen?", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            Status.Text = "Das bisherige Kürzel bleibt aktiv.";
            return false;
        }
        if (app.SetShortcut(shortcut, intercept: true, out var overrideError))
            return true;
        Status.Text = $"Das bisherige Kürzel bleibt aktiv. {overrideError}";
        return false;
    }
}
