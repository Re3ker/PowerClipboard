using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PowerClipboard;

internal sealed class ShortcutService : IDisposable
{
    private readonly HwndSource source;
    private readonly Dispatcher dispatcher;
    private readonly Action<nint, uint> onShortcut;
    private readonly WindowsNative.HookCallback keyboardCallback;
    private Shortcut? current;
    private nint hook;
    private int registration;
    private int revision;
    private uint suppressedKey;
    private bool disposed;

    internal ShortcutService(HwndSource source, Action<nint, uint> onShortcut)
    {
        this.source = source;
        dispatcher = source.Dispatcher;
        this.onShortcut = onShortcut;
        keyboardCallback = KeyboardHook;
        source.AddHook(WindowMessage);
    }

    internal bool TryApply(Shortcut value, bool intercept, out int error)
    {
        error = 0;
        if (current == value && (hook != 0) == intercept)
            return true;

        if (intercept)
        {
            if (hook == 0)
            {
                hook = WindowsNative.SetWindowsHookEx(
                    WindowsNative.LowLevelKeyboardHook, keyboardCallback, WindowsNative.GetModuleHandle(0), 0);
                if (hook == 0)
                {
                    error = Marshal.GetLastPInvokeError();
                    return false;
                }
            }

            RemoveRegistration();
        }
        else
        {
            // Reserve the new shortcut before releasing the old one.
            int newId = registration == 1 ? 2 : 1;
            if (!WindowsNative.RegisterHotKey(source.Handle, newId,
                    (uint)value.Modifiers | WindowsNative.NoRepeat, value.Key))
            {
                error = Marshal.GetLastPInvokeError();
                return false;
            }

            RemoveRegistration();
            registration = newId;
            RemoveHook();
        }

        current = value;
        revision++;
        return true;
    }

    internal void Release()
    {
        current = null;
        revision++;
        RemoveRegistration();
        RemoveHook();
    }

    private void RemoveRegistration()
    {
        if (registration == 0)
            return;

        WindowsNative.UnregisterHotKey(source.Handle, registration);
        registration = 0;
    }

    private void RemoveHook()
    {
        if (hook == 0)
            return;

        WindowsNative.UnhookWindowsHookEx(hook);
        hook = 0;
        suppressedKey = 0;
    }

    private nint WindowMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WindowsNative.HotkeyMessage || registration == 0 || wParam != registration ||
            current is not { } value)
            return 0;

        uint chord = (uint)lParam;
        if ((chord >> 16) == value.Key && (chord & 0xFFFF) == (uint)value.Modifiers)
        {
            handled = true;
            QueueOpen(value.Key);
        }

        return 0;
    }

    private nint KeyboardHook(int code, nint message, nint data)
    {
        if (code == 0 && current is { } value)
        {
            var key = Marshal.PtrToStructure<WindowsNative.KeyboardEvent>(data);
            if ((key.Flags & WindowsNative.Injected) == 0)
            {
                bool released = (key.Flags & WindowsNative.Released) != 0;
                if (key.Key == suppressedKey)
                {
                    if (released)
                        suppressedKey = 0;
                    return 1;
                }

                if (suppressedKey == 0 && !released && key.Key == value.Key &&
                    WindowsNative.GetModifiers() == value.Modifiers)
                {
                    suppressedKey = key.Key;
                    if ((value.Modifiers & (Modifiers.Windows | Modifiers.Alt)) != 0)
                        WindowsNative.PreventModifierMenu();
                    QueueOpen(key.Key);
                    return 1;
                }
            }
        }

        return WindowsNative.CallNextHookEx(0, code, message, data);
    }

    private void QueueOpen(uint key)
    {
        nint previousWindow = WindowsNative.GetForegroundWindow();
        int expectedRevision = revision;
        dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (expectedRevision == revision)
                onShortcut(previousWindow, key);
        });
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        Release();
        source.RemoveHook(WindowMessage);
    }
}
