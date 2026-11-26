using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static PowerClipboard.WindowsNative;

namespace PowerClipboard;

internal sealed record MenuPlacement(MenuPosition Position, WindowsNative.Point? Anchor, Rectangle Work)
{
    internal static MenuPlacement Capture(MenuPosition position, nint foreground, WindowsNative.Point? inputAnchor)
    {
        WindowsNative.Point? anchor = position == MenuPosition.Input ? inputAnchor : null;
        if (position == MenuPosition.Mouse && GetCursorPos(out var cursor))
            anchor = cursor;
        nint monitor = anchor is { } point ? MonitorFromPoint(point, 2) : MonitorFromWindow(foreground, 2);
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            var work = SystemParameters.WorkArea;
            info.Work = new Rectangle((int)work.Left, (int)work.Top, (int)work.Right, (int)work.Bottom);
        }
        return new MenuPlacement(position, anchor, info.Work);
    }

    internal void Prepare(nint window) => SetWindowPos(window, 0, Work.Left + 12, Work.Top + 12, 0, 0, 0x0015);

    internal void Place(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        if (!GetWindowRect(handle, out var bounds))
            return;
        int width = Math.Min(bounds.Right - bounds.Left, Work.Right - Work.Left - 8);
        int height = Math.Min(bounds.Bottom - bounds.Top, Work.Bottom - Work.Top - 8);
        if (width <= 0 || height <= 0)
            return;
        int left = Work.Right - width - 14;
        int top = Work.Bottom - height - 14;
        if (Anchor is { } point)
        {
            left = point.X + 8;
            top = Position == MenuPosition.Mouse ? point.Y - height : point.Y + 6;
            if (left + width > Work.Right)
                left = point.X - width - 8;
            if (top + height > Work.Bottom && Position == MenuPosition.Input)
                top = point.Y - height - 8;
        }
        left = Math.Clamp(left, Work.Left + 4, Work.Right - width - 4);
        top = Math.Clamp(top, Work.Top + 4, Work.Bottom - height - 4);
        SetWindowPos(handle, 0, left, top, width, height, 0x0014);
    }
}
