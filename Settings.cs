using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace PowerClipboard;

internal enum MenuPosition { Caret, Corner, Mouse }

internal sealed record Settings
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 5000;
    public int HistoryLimit { get; init; } = DefaultLimit;
    public bool PersistHistory { get; init; }
    public bool CheckForUpdates { get; init; } = true;
    public bool KeepHistoryOpen { get; init; }
    public bool CopyOnSelect { get; init; } = true;
    public bool PasteOnSelect { get; init; } = true;
    public bool Text { get; init; } = true;
    public bool Images { get; init; } = true;
    public bool RichText { get; init; } = true;
    public bool Files { get; init; }
    public bool Other { get; init; }
    public MenuPosition Position { get; init; }
    public Shortcut Hotkey { get; init; } = Shortcut.WinV;
    public bool OverrideHotkey { get; init; }
    public string Language { get; init; } = "en";

    internal bool Includes(ClipKind kind) => kind switch
    {
        ClipKind.Text => Text,
        ClipKind.Image => Images,
        ClipKind.RichText => RichText,
        ClipKind.Files => Files,
        _ => Other
    };

    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PowerClipboard");
    private static string PathName => Path.Combine(Folder, "settings.json");
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "PowerClipboard";

    internal static Settings Load()
    {
        try
        {
            var value = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(PathName));
            if (value is not null)
                return value with
                {
                    HistoryLimit = Math.Clamp(value.HistoryLimit, 1, MaxLimit),
                    Position = Enum.IsDefined(value.Position) ? value.Position : MenuPosition.Caret,
                    Hotkey = value.Hotkey.IsSupported ? value.Hotkey : Shortcut.WinV,
                    Language = value.Language == "de" ? "de" : "en"
                };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        return new Settings();
    }

    internal void Save() => WriteJson(PathName, this);

    internal static void WriteJson<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        using (var stream = File.Create(temporary))
            JsonSerializer.Serialize(stream, value);
        File.Move(temporary, path, overwrite: true);
    }

    internal static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunPath);
            return key?.GetValue(RunName) is string;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return false;
        }
    }

    internal static void SetAutoStart(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunPath);
        if (enabled)
        {
            var executable = Environment.ProcessPath ?? throw new IOException(Localizer.Get("MissingAppPath"));
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                throw new IOException(Localizer.Get("AutoStartRequiresExe"));
            key.SetValue(RunName, $"\"{executable}\"");
        }
        else
        {
            key.DeleteValue(RunName, throwOnMissingValue: false);
        }
    }

    internal static void RemoveOwnedAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunPath, writable: true);
        if (Environment.ProcessPath is { } executable && key?.GetValue(RunName) is string command &&
            string.Equals(command, $"\"{executable}\"", StringComparison.OrdinalIgnoreCase))
            key.DeleteValue(RunName, throwOnMissingValue: false);
    }
}
