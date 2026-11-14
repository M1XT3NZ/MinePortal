using System.Globalization;
using Avalonia.Data.Converters;
using MinePortal.Helpers;

namespace MinePortal.Converters;

/// <summary>Turns a Home sort-mode key (e.g. "LastPlayed") into its localized label.</summary>
public sealed class SortModeLabelConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string mode || string.IsNullOrWhiteSpace(mode))
        {
            return string.Empty;
        }

        var fallback = mode switch
        {
            "LastPlayed" => "Recently played",
            "MostPlayed" => "Most played",
            "Name" => "Name",
            "PinnedFirst" => "Pinned first",
            "Manual" => "Custom order",
            _ => mode
        };

        return LocalizationLoader.Get($"Home.Sort.{mode}", fallback);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
