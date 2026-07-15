using System.Globalization;
using Avalonia.Data.Converters;

namespace MinePortal.Converters;

public sealed class BooleanToOpacityConverter : IValueConverter
{
    public double TrueOpacity { get; set; } = 1;

    public double FalseOpacity { get; set; } = 0;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? TrueOpacity : FalseOpacity;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is double opacity && opacity > 0;
    }
}
