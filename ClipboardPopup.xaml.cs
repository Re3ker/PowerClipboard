using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Threading;

namespace PowerClipboard;

public partial class ClipboardPopup : Window
{
    private readonly History history;
    private readonly bool canSelect;
    private readonly Action showSettings;
    private readonly HashSet<ClipEntry> marked = new(ReferenceEqualityComparer.Instance);
    private bool scrolling;
    private TimeSpan? lastScrollFrame;
    private ScrollViewer? historyScroll;
    private ScrollBar? historyBar;
    private double scrollTarget;
    private Row? pressedRow;
    private Point pressPosition;
    private PopupDismissal? dismissal;
    private bool searchExpanded;
    private bool closing;
    internal event Action<ClipEntry>? EntrySelected;
    internal nint SourceWindow { get; }
    internal bool KeepOpen { get; }
    private PasteTarget? searchTarget;
    internal PasteTarget? SearchTarget => IsActive && WindowsNative.GetForegroundWindow() == new WindowInteropHelper(this).Handle
        ? searchTarget : null;

    internal ClipboardPopup(History history, MenuPlacement placement, bool canSelect, string shortcut,
        Action showSettings, nint sourceWindow, bool keepOpen)
    {
        this.history = history;
        this.canSelect = canSelect;
        this.showSettings = showSettings;
        SourceWindow = sourceWindow;
        KeepOpen = keepOpen;
        InitializeComponent();
        Language = XmlLanguage.GetLanguage(Localizer.Current.Code);
        if (KeepOpen)
            DragHandle.Cursor = Cursors.SizeAll;
        ShortcutLabel.Text = shortcut;
        ShortcutLabel.ToolTip = Localizer.Format("RefocusSearch", shortcut);
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            WindowsNative.PreventWindowActivation(handle);
            HwndSource.FromHwnd(handle)?.AddHook(OnWindowMessage);
            WindowsNative.ApplyDarkFrame(handle, compact: true);
            placement.Prepare(handle);
        };
        Loaded += (_, _) =>
        {
            if (!KeepOpen)
                dismissal = new PopupDismissal(new WindowInteropHelper(this).Handle,
                    SourceWindow != 0 ? SourceWindow : WindowsNative.GetForegroundWindow(), Dispatcher, Dismiss);
            placement.Place(this);
            PrepareHistoryScroll();
            Refresh();
        };
        Closing += (_, _) => closing = true;
        Deactivated += (_, _) =>
        {
            searchTarget = null;
            if (!KeepOpen && !closing)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (!IsActive) Dismiss(); });
        };
        history.Changed += Refresh;
        Closed += (_, _) =>
        {
            StopScroll();
            dismissal?.Dispose();
            history.Changed -= Refresh;
        };
        PreviewKeyDown += OnKey;
    }

    internal void FocusSearch()
    {
        if (closing)
            return;
        if (!IsActive)
        {
            var foreground = WindowsNative.GetForegroundWindow();
            searchTarget = KeepOpen || foreground == SourceWindow ? PasteTarget.Capture(foreground) : null;
            if (!Activate())
            {
                searchTarget = null;
                return;
            }
        }
        SetSearchExpanded(true);
        Search.Focus();
    }

    private void FocusSearchOnClick(object sender, MouseButtonEventArgs e) => FocusSearch();

    private void ToggleSearch(object sender, RoutedEventArgs e)
    {
        if (!searchExpanded)
        {
            FocusSearch();
            return;
        }

        SearchToggle.Focus();
        Search.Clear();
        SetSearchExpanded(false);
    }

    private void SetSearchExpanded(bool expanded)
    {
        if (expanded == searchExpanded)
            return;

        searchExpanded = expanded;
        SearchBox.IsHitTestVisible = expanded;
        var label = expanded ? Localizer.Get("CloseSearch") : Localizer.Get("OpenSearch");
        System.Windows.Automation.AutomationProperties.SetName(SearchToggle, label);
        SearchToggle.ToolTip = label;
        if (expanded)
            SearchBox.Visibility = Visibility.Visible;

        var duration = TimeSpan.FromMilliseconds(expanded ? 180 : 140);
        var fade = new DoubleAnimation(expanded ? 1 : 0, duration);
        if (!expanded)
            fade.Completed += (_, _) =>
            {
                if (!searchExpanded)
                    SearchBox.Visibility = Visibility.Collapsed;
            };
        SearchBox.BeginAnimation(OpacityProperty, fade);
        SearchScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(expanded ? 1 : .84, duration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private nint OnWindowMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int MouseActivate = 0x0021;
        const int NoActivate = 3;
        if (message != MouseActivate)
            return 0;

        handled = true;
        return NoActivate;
    }

    private void Dismiss()
    {
        if (!closing)
            Close();
    }

    private void BeginHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (!KeepOpen || e.LeftButton != MouseButtonState.Pressed)
            return;
        e.Handled = true;
        var previous = WindowsNative.GetForegroundWindow();
        DragMove();
        if (previous != 0 && previous != new WindowInteropHelper(this).Handle && IsActive)
            WindowsNative.SetForegroundWindow(previous);
    }

    private void PrepareHistoryScroll()
    {
        Entries.ApplyTemplate();
        historyScroll = Entries.Template.FindName("HistoryScroll", Entries) as ScrollViewer;
        historyScroll?.ApplyTemplate();
        historyBar = historyScroll?.Template.FindName("PART_VerticalScrollBar", historyScroll) as ScrollBar;
        if (historyBar is null)
            return;

        historyBar.MinWidth = 0;
        historyBar.Width = 9;
        historyBar.Margin = new Thickness(7, 0, 0, 0);
        historyBar.Background = Brushes.Transparent;
        historyBar.Focusable = false;
        historyBar.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(OnScrollBarPress), true);
        historyBar.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(OnScrollBarDrag), true);
    }

    private void OnScrollBarPress(object sender, MouseButtonEventArgs e) => CancelEntryPress();

    private void OnScrollBarDrag(object sender, DragStartedEventArgs e) => CancelEntryPress();

    private void CancelEntryPress()
    {
        pressedRow = null;
        StopScroll();
    }

    private void OnEntriesWheel(object sender, MouseWheelEventArgs e)
    {
        if (historyScroll is not { ScrollableHeight: > 0 } viewer || historyBar?.IsMouseCaptureWithin == true)
            return;

        pressedRow = null;
        const double wheelNotch = 120;
        const double pixelsPerLine = 26;
        int lines = System.Windows.Forms.SystemInformation.MouseWheelScrollLines;
        double distance = lines < 0 ? viewer.ViewportHeight : lines * pixelsPerLine;
        double offset = scrolling ? scrollTarget : viewer.VerticalOffset;
        scrollTarget = Math.Clamp(offset - e.Delta / wheelNotch * distance, 0, viewer.ScrollableHeight);
        if (!scrolling && scrollTarget != viewer.VerticalOffset)
        {
            scrolling = true;
            CompositionTarget.Rendering += AnimateScroll;
        }
        e.Handled = true;
    }

    private void AnimateScroll(object? sender, EventArgs e)
    {
        if (!scrolling || historyScroll is not { } viewer)
        {
            StopScroll();
            return;
        }

        var frame = ((RenderingEventArgs)e).RenderingTime;
        double milliseconds = lastScrollFrame is { } previous ? (frame - previous).TotalMilliseconds : 16;
        if (milliseconds <= 0)
            return;
        lastScrollFrame = frame;

        double target = Math.Min(scrollTarget, viewer.ScrollableHeight);
        double offset = viewer.VerticalOffset;
        double remaining = target - offset;
        if (Math.Abs(remaining) <= 1)
        {
            viewer.ScrollToVerticalOffset(target);
            StopScroll();
        }
        else
        {
            // Keep the same easing over elapsed time at different refresh rates.
            double progress = 1 - Math.Pow(.66, milliseconds / 16);
            viewer.ScrollToVerticalOffset(offset + remaining * progress);
        }
    }

    private void StopScroll()
    {
        if (!scrolling)
            return;
        CompositionTarget.Rendering -= AnimateScroll;
        scrolling = false;
        lastScrollFrame = null;
    }

    internal void ShowError(string message)
    {
        EntryCount.Foreground = (Brush)FindResource("Error");
        EntryCount.Text = message;
    }

    private void Refresh()
    {
        StopScroll();
        pressedRow = null;
        var query = Search.Text.Trim();
        SearchPlaceholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        marked.IntersectWith(history.Entries);
        var filtered = history.VisibleEntries()
            .Where(entry => entry.Display.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .Select(entry => new Row(entry.Stored, entry.Display) { IsMarked = marked.Contains(entry.Stored) }).ToArray();
        Entries.ItemsSource = filtered;
        Entries.SelectedIndex = filtered.Length == 0 ? -1 : 0;
        EmptyState.Text = query.Length > 0
            ? Localizer.Get("NoSearchResults")
            : Localizer.Get("EmptyHistory");
        EmptyState.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Foreground = (Brush)FindResource("Muted");
        EntryCount.Text = !canSelect ? Localizer.Get("SelectionDisabled") :
            filtered.Length == 1 ? Localizer.Get("OneEntry") : Localizer.Format("EntryCount", filtered.Length);
        UpdateMarkControls();
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        marked.Clear();
        Refresh();
    }

    private int MarkScopeCount => Search.Text.Trim().Length == 0 ? history.Entries.Count : Entries.Items.Count;

    private void UpdateMarkControls()
    {
        int count = MarkScopeCount;
        MarkAll.IsEnabled = count > 0;
        string label = Localizer.Get(Search.Text.Trim().Length == 0 ? "MarkAll" : "MarkSearchResults");
        MarkAll.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(MarkAll, label);
        MarkAll.IsChecked = marked.Count == 0 ? false : marked.Count == count ? true : null;
        ClearMarked.IsEnabled = marked.Count > 0;
    }

    private void ToggleAllMarks(object sender, RoutedEventArgs e)
    {
        bool selectAll = marked.Count != MarkScopeCount;
        marked.Clear();
        var rows = Entries.Items.OfType<Row>();
        if (selectAll)
            marked.UnionWith(Search.Text.Trim().Length == 0 ? history.Entries : rows.Select(row => row.Stored));
        foreach (var row in rows)
            row.IsMarked = selectAll;
        UpdateMarkControls();
    }

    private void ToggleEntryMark(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: Row row } checkbox)
            return;
        row.IsMarked = checkbox.IsChecked == true;
        if (row.IsMarked)
            marked.Add(row.Stored);
        else
            marked.Remove(row.Stored);
        UpdateMarkControls();
    }

    private void DeleteMarked(object sender, RoutedEventArgs e) => history.Remove(marked);

    private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        StopScroll();
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        else if (e.Key is Key.Up or Key.Down && Search.IsKeyboardFocusWithin && Entries.Items.Count > 0)
        {
            Entries.SelectedIndex = Math.Clamp(Entries.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, Entries.Items.Count - 1);
            Entries.ScrollIntoView(Entries.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.FocusedElement is not CheckBox &&
                 (Search.IsKeyboardFocusWithin || Entries.IsKeyboardFocusWithin) &&
                 Entries.SelectedItem is Row row)
        {
            Select(row);
            e.Handled = true;
        }
    }

    private Row? RowAt(DependencyObject? element) =>
        element is not null && ItemsControl.ContainerFromElement(Entries, element) is ListBoxItem { DataContext: Row row }
            ? row : null;

    private void OnEntriesPointerDown(object sender, MouseButtonEventArgs e)
    {
        StopScroll();
        pressedRow = null;
        var source = e.OriginalSource as DependencyObject;
        for (var element = source; element is Visual && element is not ListBoxItem; element = VisualTreeHelper.GetParent(element))
            if (element is CheckBox)
                return;

        pressPosition = e.GetPosition(Entries);
        pressedRow = RowAt(source);
        if (!IsActive && pressedRow is not null)
            e.Handled = true;
    }

    private void OnEntriesPointerUp(object sender, MouseButtonEventArgs e)
    {
        var row = pressedRow;
        pressedRow = null;
        if (row is null || historyBar?.IsMouseCaptureWithin == true)
            return;

        var position = e.GetPosition(Entries);
        if (Math.Abs(position.X - pressPosition.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - pressPosition.Y) < SystemParameters.MinimumVerticalDragDistance &&
            ReferenceEquals(row, RowAt(Entries.InputHitTest(position) as DependencyObject)))
        {
            e.Handled = true;
            Select(row);
        }
    }

    private void Select(Row row)
    {
        if (canSelect) EntrySelected?.Invoke(row.Entry);
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        showSettings();
    }

    private void CloseMenu(object sender, RoutedEventArgs e) => Close();

    private sealed class Row(ClipEntry stored, ClipEntry entry) : INotifyPropertyChanged
    {
        private readonly Lazy<BitmapSource?> image = new(() => ClipboardFormats.Thumbnail(entry));
        private bool isMarked;
        public event PropertyChangedEventHandler? PropertyChanged;
        public ClipEntry Stored => stored;
        public ClipEntry Entry => entry;
        public bool IsMarked
        {
            get => isMarked;
            set
            {
                if (isMarked == value)
                    return;
                isMarked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMarked)));
            }
        }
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
        public string TimeLabel
        {
            get
            {
                var local = entry.Time.ToLocalTime();
                return local.ToString(local.Date == DateTime.Today ? "t" : "g", Localizer.Current.Culture);
            }
        }
        public string Preview => entry.Text.Length <= 280 ? entry.Text.Trim() : entry.Text[..280].Trim() + "…";
    }
}
