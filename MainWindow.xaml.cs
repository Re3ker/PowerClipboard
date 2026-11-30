using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;

namespace PowerClipboard;

public partial class MainWindow : Window
{
    private sealed record KeyChoice(uint Code, string Name);
    private readonly App app;
    private AvailableUpdate? availableUpdate;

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
        CheckForUpdates.IsChecked = value.CheckForUpdates;
        Position.SelectedIndex = (int)value.Position;
        LanguageSelector.SelectedIndex = value.Language == "de" ? 1 : 0;
        Language = XmlLanguage.GetLanguage(Localizer.Current.Code);
        ShowShortcut(value.Hotkey);
        ActiveShortcut.Text = value.Hotkey.Label;
        Status.Text = app.StartupIssue ?? "";
        ShowUpdate(app.Updates.CachedUpdate, checkedNow: false);
    }

    private bool CanApplyUpdate => availableUpdate is { MsiHash: not null, HasSignature: true } &&
        UpdateService.IsInstalled && UpdateTrust.HasPublisher;

    internal void ShowUpdate(AvailableUpdate? update, bool checkedNow)
    {
        availableUpdate = update;
        var current = Localizer.Format("CurrentVersion", UpdateService.CurrentVersion);
        UpdateStatus.Text = update is not null ? $"{current} {Localizer.Format("UpdateAvailable", update.Version)}" :
            checkedNow ? $"{current} {Localizer.Get("NoStableUpdate")}" : current;
        ApplyUpdateButton.Visibility = update is null ? Visibility.Collapsed : Visibility.Visible;
        ApplyUpdateButton.Content = CanApplyUpdate ? Localizer.Get("InstallUpdate") :
            !UpdateService.IsInstalled && update?.HasZip == true ? Localizer.Get("DownloadZip") : Localizer.Get("OpenRelease");
    }

    private async void CheckUpdates(object sender, RoutedEventArgs e)
    {
        SetUpdateBusy(true);
        UpdateStatus.Text = Localizer.Get("CheckingUpdates");
        try
        {
            ShowUpdate(await app.Updates.CheckAsync(automatic: false, app.UpdateCancellation), checkedNow: true);
        }
        catch (Exception error) when (UpdateService.IsCheckError(error))
        {
            UpdateStatus.Text = Localizer.Get("UpdateCheckFailed");
        }
        finally { SetUpdateBusy(false); }
    }

    private async void ApplyUpdate(object sender, RoutedEventArgs e)
    {
        if (availableUpdate is not { } update)
            return;
        SetUpdateBusy(true);
        try
        {
            if (!CanApplyUpdate)
            {
                string url = !UpdateService.IsInstalled && update.HasZip ? update.ZipUrl : update.ReleaseUrl;
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
                return;
            }

            string message = Localizer.Format("ConfirmUpdate", update.Version);
            if (!app.Options.PersistHistory)
                message += "\n\n" + Localizer.Get("SessionHistoryEnds");
            if (!string.IsNullOrWhiteSpace(update.Notes))
                message += $"\n\n{update.Notes}";
            if (MessageBox.Show(this, message, Localizer.Get("UpdateTitle"), MessageBoxButton.YesNo,
                MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;

            UpdateStatus.Text = Localizer.Get("DownloadingUpdate");
            await UpdateService.StartInstallation(update, app.UpdateCancellation);
            app.Shutdown();
        }
        catch (Exception error) when (UpdateService.IsCheckError(error) || error is UnauthorizedAccessException
            or System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException)
        {
            UpdateStatus.Text = error.Message;
        }
        finally { SetUpdateBusy(false); }
    }

    private void SetUpdateBusy(bool busy)
    {
        CheckUpdatesButton.IsEnabled = !busy;
        ApplyUpdateButton.IsEnabled = !busy;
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
            Status.Text = Localizer.Format("InvalidHistoryLimit", Settings.MaxLimit);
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
            Status.Text = Localizer.Get("InvalidShortcut");
            return;
        }

        if ((shortcut != app.Options.Hotkey || app.StartupIssue is not null) && !ChangeShortcut(shortcut))
            return;

        var value = app.Options with
        {
            HistoryLimit = limit,
            PersistHistory = PersistHistory.IsChecked == true,
            CheckForUpdates = CheckForUpdates.IsChecked == true,
            KeepHistoryOpen = KeepHistoryOpen.IsChecked == true,
            CopyOnSelect = CopyOnSelect.IsChecked == true,
            PasteOnSelect = PasteOnSelect.IsChecked == true,
            Text = TextFormat.IsChecked == true,
            Images = ImageFormat.IsChecked == true,
            RichText = RichTextFormat.IsChecked == true,
            Files = FileFormat.IsChecked == true,
            Other = OtherFormat.IsChecked == true,
            Position = (MenuPosition)Position.SelectedIndex,
            Language = (LanguageSelector.SelectedItem as ComboBoxItem)?.Tag as string ?? "en"
        };
        bool changedLanguage = value.Language != app.Options.Language;
        Status.Text = app.SaveOptions(value, AutoStart.IsChecked == true) ?? Localizer.Get("SettingsSaved");
        if (changedLanguage && app.Options.Language == value.Language)
        {
            Language = XmlLanguage.GetLanguage(Localizer.Current.Code);
            ShowUpdate(availableUpdate, checkedNow: false);
        }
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
            if (app.SetShortcut(shortcut, builtIn, out var error, out bool inUse))
                return true;
            if (!inUse)
            {
                Status.Text = Localizer.Format("ShortcutActivationFailed", error ?? "");
                return false;
            }
        }

        string message = Localizer.Format(likelyConflict ? "PossibleShortcutConflict" : "ShortcutConflict", shortcut.Label);
        if (MessageBox.Show(this, message, Localizer.Get("ConfirmShortcut"), MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            Status.Text = Localizer.Get("KeepShortcut");
            return false;
        }
        if (app.SetShortcut(shortcut, intercept: true, out var overrideError, out _))
            return true;
        Status.Text = $"{Localizer.Get("KeepShortcut")} {overrideError}";
        return false;
    }
}
