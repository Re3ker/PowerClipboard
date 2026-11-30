using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace PowerClipboard;

internal sealed class Localizer : INotifyPropertyChanged
{
    private static readonly ResourceManager Resources = new("PowerClipboard.Resources.Strings", typeof(Localizer).Assembly);
    internal static Localizer Current { get; } = new();

    private CultureInfo culture = CultureInfo.GetCultureInfo("en");
    internal CultureInfo Culture => culture;
    public string Code => culture.Name;
    public event PropertyChangedEventHandler? PropertyChanged;
    public string this[string key] => Resources.GetString(key, culture) ?? key;

    internal static string Get(string key) => Current[key];
    internal static string Format(string key, params object[] values) => string.Format(Current.culture, Get(key), values);

    internal void Set(string? code)
    {
        var next = code == "de" ? "de" : "en";
        if (next == Code)
            return;
        culture = CultureInfo.GetCultureInfo(next);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Code)));
    }
}
