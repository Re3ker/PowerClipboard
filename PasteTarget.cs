using System.Windows.Automation;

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

    internal WindowsNative.Point? Caret()
    {
        if (!WindowsNative.TryGetGuiInfo(Thread, out var info) || info.Caret == 0)
            return null;
        var point = new WindowsNative.Point(info.CaretBounds.Right, info.CaretBounds.Bottom);
        return WindowsNative.ClientToScreen(info.Caret, ref point) ? point : null;
    }

    internal sealed record AccessibleField(int[] Identity, WindowsNative.Point? Anchor);

    private static readonly SemaphoreSlim AutomationRequest = new(1);

    internal async Task<AccessibleField?> FindField()
    {
        if (!AutomationRequest.Wait(0))
            return null;
        var read = Task.Run(() =>
        {
            try
            {
                if (WindowsNative.GetForegroundWindow() != Window)
                    return null;
                var element = AutomationElement.FocusedElement;
                if (element is null || element.Current.ProcessId != Process ||
                    element.Current.ControlType != ControlType.Edit &&
                    !element.TryGetCurrentPattern(TextPattern.Pattern, out _))
                    return null;
                var rect = element.Current.BoundingRectangle;
                WindowsNative.Point? point = rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0
                    ? null : new((int)rect.Right, (int)rect.Bottom);
                return new AccessibleField(element.GetRuntimeId(), point);
            }
            catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                return null;
            }
            finally { AutomationRequest.Release(); }
        });
        return await Task.WhenAny(read, Task.Delay(160)) == read ? await read : null;
    }
}
