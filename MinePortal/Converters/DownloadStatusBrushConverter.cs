using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using MinePortal.Models.Downloads;

namespace MinePortal.Converters;

/// <summary>Colours a download status: green done, red failed, accent running, muted otherwise.</summary>
public sealed class DownloadStatusBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            DownloadStatus.Completed => "SuccessBrush",
            DownloadStatus.Failed => "ErrorBrush",
            DownloadStatus.Downloading => "AccentBrush",
            DownloadStatus.Cancelled => "WarningBrush",
            _ => "MutedTextBrush"
        };

        return ResourceLookup.Find<IBrush>(key) ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
