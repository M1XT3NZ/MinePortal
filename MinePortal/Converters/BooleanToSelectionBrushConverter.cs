using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Styling;

namespace MinePortal.Converters;

public sealed class BooleanToSelectionBrushConverter : IValueConverter
{
    public IBrush SelectedBrush { get; set; } = new SolidColorBrush(Color.Parse("#1B1F24"));

    public IBrush UnselectedBrush { get; set; } = Brushes.Transparent;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not true)
        {
            return UnselectedBrush;
        }

        if (Application.Current is { } app
            && app.TryGetResource("NavSelectedBrush", app.ActualThemeVariant, out var resource)
            && resource is IBrush brush)
        {
            return brush;
        }

        return SelectedBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return AvaloniaProperty.UnsetValue;
    }
}
