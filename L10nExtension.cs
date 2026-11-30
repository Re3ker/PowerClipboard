using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace PowerClipboard;

[MarkupExtensionReturnType(typeof(object))]
public sealed class L10nExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(Localizer.Code))
        {
            Source = Localizer.Current,
            Mode = BindingMode.OneWay,
            Converter = TranslationConverter.Instance,
            ConverterParameter = key
        }.ProvideValue(serviceProvider);

    private sealed class TranslationConverter : IValueConverter
    {
        internal static TranslationConverter Instance { get; } = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            Localizer.Get((string)parameter);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
