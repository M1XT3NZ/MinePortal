using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace MinePortal.Converters;

/// <summary>Maps a shell navigation item's abbreviation to its sidebar glyph.</summary>
public sealed class NavigationIconConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = (value as string) switch
        {
            "Home" => "Icon.Home",
            "Browse" => "Icon.Compass",
            "Down" => "Icon.Download",
            "Set" => "Icon.Settings",
            _ => "Icon.Cube"
        };

        return ResourceLookup.Find<Geometry>(key);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

internal static class ResourceLookup
{
    public static T? Find<T>(string key)
        where T : class
    {
        if (Application.Current is { } application
            && application.TryGetResource(key, application.ActualThemeVariant, out var resource)
            && resource is T typed)
        {
            return typed;
        }

        return null;
    }
}
