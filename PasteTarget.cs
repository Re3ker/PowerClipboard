using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace PowerClipboard;

internal sealed record PasteTarget(nint Window, uint Process, uint Thread, nint Focus)
{
    internal static PasteTarget? Capture(nint window)
    {
        if (window == 0 || window != WindowsNative.GetForegroundWindow())
            return null;
        uint thread = WindowsNative.GetWindowThreadProcessId(window, out uint process);
        if (thread == 0 || process == Environment.ProcessId)
            return null;
        nint focus = WindowsNative.GetFocusedWindow(thread);
        return focus == 0 ? null : new PasteTarget(window, process, thread, focus);
    }

    internal bool HasFocus() =>
        WindowsNative.GetWindowThreadProcessId(Window, out uint process) == Thread &&
        process == Process && WindowsNative.GetFocusedWindow(Thread) == Focus &&
        WindowsNative.GetForegroundWindow() == Window;

    internal bool HasTextFocus(AccessibleField? field) => field?.IsTextField == true || Caret() is not null;

    internal WindowsNative.Rectangle? Caret()
    {
        if (!WindowsNative.TryGetGuiInfo(Thread, out var info) || info.Caret == 0)
            return null;
        var bounds = info.CaretBounds;
        if (bounds.Bottom <= bounds.Top)
            return null;
        var top = new WindowsNative.Point(bounds.Left, bounds.Top);
        var bottom = new WindowsNative.Point(bounds.Right, bounds.Bottom);
        return WindowsNative.ClientToScreen(info.Caret, ref top) && WindowsNative.ClientToScreen(info.Caret, ref bottom)
            ? new WindowsNative.Rectangle(top.X, top.Y, bottom.X, bottom.Y)
            : null;
    }

    internal sealed record AccessibleField(int[]? Identity, WindowsNative.Rectangle? Caret, bool IsTextField);

    private static readonly SemaphoreSlim AutomationRequest = new(1);

    internal async Task<AccessibleField?> FindField(bool locateCaret = false)
    {
        if (!AutomationRequest.Wait(0))
            return null;
        var read = Task.Run(async () =>
        {
            try
            {
                var field = ReadField(locateCaret);
                // The first accessibility request can wake a browser's provider before it has caret data.
                for (int retry = 0; locateCaret && field?.Caret is null && retry < 3 && HasFocus(); retry++)
                {
                    await Task.Delay(60).ConfigureAwait(false);
                    field = ReadField(locateCaret) ?? field;
                }
                return HasFocus() ? field : null;
            }
            finally { AutomationRequest.Release(); }
        });
        return await Task.WhenAny(read, Task.Delay(locateCaret ? 450 : 160)) == read ? await read : null;
    }

    private AccessibleField? ReadField(bool locateCaret)
    {
        if (!HasFocus())
            return null;
        var caret = locateCaret ? WindowsNative.GetAccessibleCaret(Focus) : null;
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element is null)
                return caret is not null ? new AccessibleField(null, caret, true) : null;

            bool isEdit = element.Current.ControlType == ControlType.Edit;
            bool hasText = element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern);
            if (locateCaret)
            {
                if (caret is null && hasText && pattern is TextPattern text)
                    caret = TryFindTextCaret(text);
                if (caret is null && isEdit)
                    caret = FieldStart(element.Current.BoundingRectangle);
            }
            return new AccessibleField(element.GetRuntimeId(), caret, isEdit || hasText);
        }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or COMException)
        {
            return caret is not null ? new AccessibleField(null, caret, true) : null;
        }
    }

    private static WindowsNative.Rectangle? TryFindTextCaret(TextPattern pattern)
    {
        try { return FindTextCaret(pattern); }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException
            or NotSupportedException or COMException)
        {
            return null;
        }
    }

    private static WindowsNative.Rectangle? FindTextCaret(TextPattern pattern)
    {
        if (pattern.GetSelection() is not [var selection] ||
            selection.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is true)
            return null;

        var caret = selection.Clone();
        // Providers often return no rectangle for a collapsed range. Use the edge
        // of the adjacent character instead, or the preceding character at the end.
        caret.MoveEndpointByRange(TextPatternRangeEndpoint.Start, caret, TextPatternRangeEndpoint.End);
        foreach (var rectangle in caret.GetBoundingRectangles())
            if (ValidRectangle(rectangle) && rectangle.Width <= 2)
                return AtCharacterEdge(rectangle, rectangle.Left);
        var next = caret.Clone();
        if (next.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1) == 1 &&
            TryGetVisibleCharacter(next, out var following))
            return AtCharacterEdge(following, following.Left);

        if (caret.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1) == -1 &&
            TryGetVisibleCharacter(caret, out var preceding))
            return AtCharacterEdge(preceding, preceding.Right);

        return null;
    }

    private static bool TryGetVisibleCharacter(TextPatternRange range, out Rect rectangle)
    {
        rectangle = range.GetBoundingRectangles().FirstOrDefault(rect =>
            rect.Width > 0 && ValidRectangle(rect));
        return rectangle.Width > 0 && rectangle.Height > 0;
    }

    private static bool ValidRectangle(Rect rectangle) =>
        rectangle.Height > 0 && double.IsFinite(rectangle.Left) && double.IsFinite(rectangle.Top) &&
        double.IsFinite(rectangle.Right) && double.IsFinite(rectangle.Bottom);

    // Empty editors may expose only their control bounds. Approximate the first line.
    private static WindowsNative.Rectangle? FieldStart(Rect bounds) =>
        ValidRectangle(bounds) && bounds.Width > 0
            ? AtCharacterEdge(new Rect(bounds.Left, bounds.Top, bounds.Width, Math.Min(bounds.Height, 24)), bounds.Left)
            : null;

    private static WindowsNative.Rectangle AtCharacterEdge(Rect rectangle, double edge)
    {
        int x = (int)Math.Round(edge);
        return new WindowsNative.Rectangle(x, (int)Math.Floor(rectangle.Top), x, (int)Math.Ceiling(rectangle.Bottom));
    }
}
