using System.Globalization;
using Avalonia.Data.Converters;

namespace HarvestLink.Desktop;

public class StringEqualsConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null || parameter == null)
            return false;

        var strValue = value.ToString() ?? "";
        var strParameter = parameter.ToString() ?? "";

        return strValue.Equals(strParameter, StringComparison.OrdinalIgnoreCase);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

