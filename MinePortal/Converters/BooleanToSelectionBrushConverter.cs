using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MinePortal.Converters;

public sealed class BooleanToSelectionBrushConverter : IValueConverter
{
    public IBrush SelectedBrush { get; set; } = new SolidColorBrush(Color.Parse("#4F8CFF"));

    public IBrush UnselectedBrush { get; set; } = Brushes.Transparent;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is true ? SelectedBrush : UnselectedBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return AvaloniaProperty.UnsetValue;
    }
}
