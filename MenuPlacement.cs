using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static PowerClipboard.WindowsNative;

namespace PowerClipboard;

internal sealed record MenuPlacement(MenuPosition Position, Rectangle? Anchor, Rectangle Work)
{
    internal static MenuPlacement Capture(MenuPosition position, nint foreground, Rectangle? caret)
    {
        Rectangle? anchor = position == MenuPosition.Caret ? caret : null;
        if (position == MenuPosition.Mouse && GetCursorPos(out var cursor))
            anchor = new Rectangle(cursor.X, cursor.Y, cursor.X, cursor.Y);
        nint monitor = anchor is { } location ? MonitorFromPoint(new WindowsNative.Point(location.Right, location.Top), 2)
            : MonitorFromWindow(foreground, 2);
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
        if (CalculateBounds(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top) is { } placed)
            SetWindowPos(handle, 0, placed.Left, placed.Top, placed.Right - placed.Left, placed.Bottom - placed.Top, 0x0014);
    }

    internal Rectangle? CalculateBounds(int width, int height)
    {
        width = Math.Min(width, Work.Right - Work.Left - 8);
        height = Math.Min(height, Work.Bottom - Work.Top - 8);
        if (width <= 0 || height <= 0)
            return null;
        int left = Work.Right - width - 14;
        int top = Work.Bottom - height - 14;
        if (Anchor is { } anchor)
        {
            left = anchor.Right + 8;
            top = Position == MenuPosition.Mouse ? anchor.Top - height : anchor.Bottom + 6;
            if (left + width > Work.Right)
                left = anchor.Left - width - 8;
            if (top + height > Work.Bottom && Position == MenuPosition.Caret)
                top = anchor.Top - height - 6;
        }
        left = Math.Clamp(left, Work.Left + 4, Work.Right - width - 4);
        top = Math.Clamp(top, Work.Top + 4, Work.Bottom - height - 4);
        return new Rectangle(left, top, left + width, top + height);
    }
}
