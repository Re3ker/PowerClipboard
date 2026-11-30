using System.Runtime.InteropServices;

namespace PowerClipboard;

[Flags]
internal enum Modifiers : uint
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8
}

internal readonly record struct Shortcut(Modifiers Modifiers, uint Key)
{
    internal static readonly Shortcut WinV = new(Modifiers.Windows, 'V');

    internal bool IsSupported =>
        (Modifiers & (Modifiers.Control | Modifiers.Alt | Modifiers.Windows)) != 0 &&
        (Modifiers & ~(Modifiers.Alt | Modifiers.Control | Modifiers.Shift | Modifiers.Windows)) == 0 &&
        Key is >= 'A' and <= 'Z' or >= '0' and <= '9' or >= 0x70 and <= 0x7A &&
        this != new Shortcut(Modifiers.Control, 'V') &&
        this != new Shortcut(Modifiers.Windows, 'L');

    internal string Label => string.Join(" + ", new[]
    {
        Modifiers.HasFlag(Modifiers.Windows) ? "Win" : "",
        Modifiers.HasFlag(Modifiers.Control) ? Localizer.Get("Control") : "",
        Modifiers.HasFlag(Modifiers.Alt) ? "Alt" : "",
        Modifiers.HasFlag(Modifiers.Shift) ? Localizer.Get("Shift") : "",
        Key is >= 0x70 and <= 0x7A ? $"F{Key - 0x6F}" : ((char)Key).ToString()
    }.Where(part => part.Length > 0));
}

internal static class WindowsNative
{
    internal const int HotkeyMessage = 0x0312;
    internal const int HotkeyAlreadyRegistered = 1409;
    internal const uint NoRepeat = 0x4000;
    internal const int LowLevelKeyboardHook = 13;
    internal const uint Injected = 0x10;
    internal const uint Released = 0x80;
    internal const int ClipboardUpdate = 0x031D;

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardEvent
    {
        internal uint Key;
        internal uint ScanCode;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GuiThreadInfo
    {
        internal uint Size;
        internal uint Flags;
        internal nint Active;
        internal nint Focus;
        internal nint Capture;
        internal nint MenuOwner;
        internal nint MoveSize;
        internal nint Caret;
        internal Rectangle CaretBounds;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal record struct Point(int X, int Y);

    [StructLayout(LayoutKind.Sequential)]
    internal record struct Rectangle(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        internal uint Size;
        internal Rectangle Monitor;
        internal Rectangle Work;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        internal uint Type;
        internal InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] internal KeyboardInput Keyboard;
        [FieldOffset(0)] internal MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        internal ushort Key;
        internal ushort ScanCode;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        internal int X;
        internal int Y;
        internal uint Data;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    internal delegate nint HookCallback(int code, nint message, nint data);
    internal delegate void WinEventCallback(nint hook, uint eventId, nint window, int objectId,
        int childId, uint thread, uint time);

    [DllImport("user32.dll")]
    internal static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventCallback callback,
        uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    internal static extern bool UnhookWinEvent(nint hook);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static extern nint SetWindowsHookEx(int kind, HookCallback callback, nint module, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    internal static extern nint GetModuleHandle(nint name);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint window, int index, int value);

    internal static void PreventWindowActivation(nint window)
    {
        const int extendedStyle = -20;
        const int noActivate = 0x08000000;
        SetWindowLong(window, extendedStyle, GetWindowLong(window, extendedStyle) | noActivate);
    }

    [DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint id, ref GuiThreadInfo info);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(nint window, uint objectId, in Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out Accessibility.IAccessible accessible);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool AddClipboardFormatListener(nint window);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RemoveClipboardFormatListener(nint window);

    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    internal static extern bool GetCursorPos(out Point position);

    [DllImport("user32.dll")]
    internal static extern bool ClientToScreen(nint window, ref Point position);

    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint window, out Rectangle bounds);

    [DllImport("user32.dll")]
    internal static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll")]
    internal static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    internal static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo value);

    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(nint window, nint order, int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in uint value, uint size);

    internal static void ApplyDarkFrame(nint window, bool compact)
    {
        DwmSetWindowAttribute(window, 20, 1, sizeof(uint));
        DwmSetWindowAttribute(window, 33, compact ? 3u : 2u, sizeof(uint));
        DwmSetWindowAttribute(window, 34, 0x003C2D33, sizeof(uint));
        DwmSetWindowAttribute(window, 35, 0x00231A1E, sizeof(uint));
        DwmSetWindowAttribute(window, 36, 0x00FAEFF4, sizeof(uint));
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    internal static nint GetFocusedWindow(uint threadId)
    {
        return TryGetGuiInfo(threadId, out var info) ? info.Focus : 0;
    }

    internal static bool TryGetGuiInfo(uint threadId, out GuiThreadInfo info)
    {
        info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        return GetGUIThreadInfo(threadId, ref info);
    }

    internal static Rectangle? GetAccessibleCaret(nint window)
    {
        const uint objidCaret = unchecked((uint)-8);
        var iid = typeof(Accessibility.IAccessible).GUID;
        if (AccessibleObjectFromWindow(window, objidCaret, in iid, out var accessible) != 0)
            return null;
        try
        {
            const int childIdSelf = 0;
            accessible.accLocation(out int left, out int top, out int width, out int height, childIdSelf);
            if (width < 0 || height <= 0 || !GetWindowRect(window, out var bounds) ||
                left < bounds.Left || left > bounds.Right || top < bounds.Top || top >= bounds.Bottom)
                return null;
            return new Rectangle(left, top, left + width, top + height);
        }
        catch (COMException) { return null; }
    }

    internal static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static Modifiers GetModifiers()
    {
        var modifiers = Modifiers.None;
        if (IsKeyDown(0x12)) modifiers |= Modifiers.Alt;
        if (IsKeyDown(0x11)) modifiers |= Modifiers.Control;
        if (IsKeyDown(0x10)) modifiers |= Modifiers.Shift;
        if (IsKeyDown(0x5B) || IsKeyDown(0x5C)) modifiers |= Modifiers.Windows;
        return modifiers;
    }

    internal static void PreventModifierMenu()
    {
        // Windows may treat a swallowed shortcut as a Windows or Alt key pressed alone.
        // An unassigned key transition lets the shell recognize that it was a chord.
        SendKeys([Key(0xFF), Key(0xFF, true)]);
    }

    internal static bool SendPaste()
    {
        const ushort control = 0xA2;
        const ushort v = 'V';
        var sent = SendKeys([Key(control), Key(v), Key(v, true), Key(control, true)]);
        // Release any injected key that Windows accepted before a partial failure.
        if (sent is 1 or 3)
            SendKeys([Key(control, true)]);
        else if (sent == 2)
            SendKeys([Key(v, true), Key(control, true)]);
        return sent == 4;
    }

    private static uint SendKeys(Input[] inputs) =>
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());

    private static Input Key(ushort key, bool up = false) => new()
    {
        Type = 1,
        Data = new InputData
        {
            Keyboard = new KeyboardInput
            {
                Key = key,
                ScanCode = (ushort)MapVirtualKeyW(key, 0),
                Flags = up ? 2u : 0
            }
        }
    };
}
