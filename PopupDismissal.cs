using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace PowerClipboard;

internal sealed class PopupDismissal : IDisposable
{
    private const uint ForegroundEvent = 3;
    private const int LowLevelMouseHook = 14;
    private readonly nint popup;
    private readonly nint source;
    private readonly Dispatcher dispatcher;
    private readonly Action dismiss;
    private readonly WindowsNative.HookCallback mouseCallback;
    private readonly WindowsNative.WinEventCallback foregroundCallback;
    private readonly DispatcherTimer foregroundCheck;
    private readonly nint mouseHook;
    private readonly nint foregroundHook;
    private bool disposed;

    internal PopupDismissal(nint popup, nint source, Dispatcher dispatcher, Action dismiss)
    {
        this.popup = popup;
        this.source = source;
        this.dispatcher = dispatcher;
        this.dismiss = dismiss;
        mouseCallback = OnMouse;
        foregroundCallback = OnForeground;
        mouseHook = WindowsNative.SetWindowsHookEx(LowLevelMouseHook, mouseCallback, WindowsNative.GetModuleHandle(0), 0);
        foregroundHook = WindowsNative.SetWinEventHook(ForegroundEvent, ForegroundEvent, 0, foregroundCallback, 0, 0, 0);
        // Some foreground transitions can arrive without a matching accessibility event.
        foregroundCheck = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        foregroundCheck.Tick += (_, _) => CheckForeground(WindowsNative.GetForegroundWindow());
        foregroundCheck.Start();
        CheckForeground(WindowsNative.GetForegroundWindow());
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        if (!disposed && code == 0 && (int)message is 0x0201 or 0x0204 or 0x0207 or 0x020B &&
            WindowsNative.GetWindowRect(popup, out var bounds))
        {
            var point = Marshal.PtrToStructure<WindowsNative.Point>(data);
            if (point.X < bounds.Left || point.X >= bounds.Right || point.Y < bounds.Top || point.Y >= bounds.Bottom)
                dispatcher.BeginInvoke(DispatcherPriority.Input, ClosePopup);
        }
        return WindowsNative.CallNextHookEx(0, code, message, data);
    }

    private void OnForeground(nint hook, uint eventId, nint window, int objectId, int childId, uint thread, uint time) =>
        CheckForeground(window);

    private void CheckForeground(nint window)
    {
        if (!disposed && window != 0 && window != source && window != popup)
            dispatcher.BeginInvoke(DispatcherPriority.Input, ClosePopup);
    }

    private void ClosePopup()
    {
        if (!disposed)
            dismiss();
    }

    public void Dispose()
    {
        disposed = true;
        foregroundCheck.Stop();
        if (mouseHook != 0)
            WindowsNative.UnhookWindowsHookEx(mouseHook);
        if (foregroundHook != 0)
            WindowsNative.UnhookWinEvent(foregroundHook);
    }
}
