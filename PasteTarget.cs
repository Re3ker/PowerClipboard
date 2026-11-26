using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows;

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

    internal sealed record AccessibleField(int[] Identity, WindowsNative.Rectangle? Caret);

    private static readonly SemaphoreSlim AutomationRequest = new(1);

    internal async Task<AccessibleField?> FindField(bool locateCaret = false)
    {
        if (!AutomationRequest.Wait(0))
            return null;
        var read = Task.Run(() =>
        {
            try
            {
                if (!HasFocus())
                    return null;
                var element = AutomationElement.FocusedElement;
                if (element is null)
                    return null;
                var hasText = element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern);
                if (element.Current.ControlType != ControlType.Edit && !hasText)
                    return null;
                var identity = element.GetRuntimeId();
                var caret = locateCaret && pattern is TextPattern text ? TryFindTextCaret(text) : null;
                return HasFocus() ? new AccessibleField(identity, caret) : null;
            }
            catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                return null;
            }
            finally { AutomationRequest.Release(); }
        });
        return await Task.WhenAny(read, Task.Delay(160)) == read ? await read : null;
    }

    private static WindowsNative.Rectangle? TryFindTextCaret(TextPattern pattern)
    {
        try { return FindTextCaret(pattern); }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException
            or NotSupportedException or System.Runtime.InteropServices.COMException)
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
            rect.Width > 0 && rect.Height > 0 && double.IsFinite(rect.Left) && double.IsFinite(rect.Bottom));
        return rectangle.Width > 0 && rectangle.Height > 0;
    }

    private static WindowsNative.Rectangle AtCharacterEdge(Rect rectangle, double edge)
    {
        int x = (int)Math.Round(edge);
        return new WindowsNative.Rectangle(x, (int)Math.Floor(rectangle.Top), x, (int)Math.Ceiling(rectangle.Bottom));
    }
}
