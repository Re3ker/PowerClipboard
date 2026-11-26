using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PowerClipboard;

public partial class ClipboardPopup : Window
{
    private readonly History history;
    private readonly bool canSelect;
    private readonly Action showSettings;
    private bool closing;
    internal event Action<ClipEntry>? EntrySelected;

    internal ClipboardPopup(History history, MenuPlacement placement, bool canSelect, string shortcut, Action showSettings)
    {
        this.history = history;
        this.canSelect = canSelect;
        this.showSettings = showSettings;
        InitializeComponent();
        ShortcutLabel.Text = shortcut;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            WindowsNative.ApplyDarkFrame(handle, compact: true);
            placement.Prepare(handle);
        };
        Loaded += (_, _) =>
        {
            placement.Place(this);
            Search.Focus();
            Refresh();
        };
        Closing += (_, _) => closing = true;
        Deactivated += (_, _) =>
        {
            if (IsVisible && !closing) Close();
        };
        history.Changed += Refresh;
        Closed += (_, _) => history.Changed -= Refresh;
        PreviewKeyDown += OnKey;
    }

    internal void BeginSelection() => closing = true;

    internal void ShowError(string message)
    {
        EntryCount.Foreground = (Brush)FindResource("Error");
        EntryCount.Text = message;
    }

    private void Refresh()
    {
        var query = Search.Text.Trim();
        SearchPlaceholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var filtered = history.VisibleEntries().Where(entry => entry.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .Select(entry => new Row(entry)).ToArray();
        Entries.ItemsSource = filtered;
        Entries.SelectedIndex = filtered.Length == 0 ? -1 : 0;
        EmptyState.Text = query.Length > 0
            ? "Keine Einträge für diese Suche"
            : "Der Verlauf ist leer. Kopiere etwas, um es hier zu sehen.";
        EmptyState.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Foreground = (Brush)FindResource("Muted");
        EntryCount.Text = !canSelect ? "Auswahlaktionen deaktiviert" : filtered.Length == 1 ? "1 Eintrag" : $"{filtered.Length} Einträge";
    }

    private void SearchChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        else if (e.Key is Key.Up or Key.Down && Search.IsKeyboardFocusWithin && Entries.Items.Count > 0)
        {
            Entries.SelectedIndex = Math.Clamp(Entries.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, Entries.Items.Count - 1);
            Entries.ScrollIntoView(Entries.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (Search.IsKeyboardFocusWithin || Entries.IsKeyboardFocusWithin) &&
                 Entries.SelectedItem is Row row)
        {
            Select(row);
            e.Handled = true;
        }
    }

    private void EntryClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject element &&
            ItemsControl.ContainerFromElement(Entries, element) is ListBoxItem { DataContext: Row row })
            Select(row);
    }

    private void Select(Row row)
    {
        if (canSelect) EntrySelected?.Invoke(row.Entry);
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        Close();
        showSettings();
    }

    private void CloseMenu(object sender, RoutedEventArgs e) => Close();

    private sealed class Row(ClipEntry entry)
    {
        private readonly Lazy<BitmapSource?> image = new(() => ClipboardFormats.Thumbnail(entry));
        public ClipEntry Entry => entry;
        public string Glyph => entry.Kind switch
        {
            ClipKind.Text => "\uE8D2",
            ClipKind.RichText => "\uE8A5",
            ClipKind.Image => "\uEB9F",
            ClipKind.Files => "\uE8B7",
            _ => "\uE8B0"
        };
        public BitmapSource? Image => image.Value;
        public bool HasImage => entry.Kind == ClipKind.Image && Image is not null;
        public string TimeLabel => entry.Time.ToLocalTime().Date == DateTime.Today
            ? entry.Time.ToLocalTime().ToString("HH:mm")
            : entry.Time.ToLocalTime().ToString("dd.MM. HH:mm");
        public string Preview => entry.Text.Length <= 280 ? entry.Text.Trim() : entry.Text[..280].Trim() + "…";
    }
}
