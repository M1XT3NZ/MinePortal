using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class LaunchLogService : ILaunchLogService
{
    private static readonly string[] ErrorMarkers =
    [
        "Exception",
        "Caused by:",
        "ERROR",
        "FATAL",
        "Crash",
        "Failed",
        "Missing or unsupported mandatory dependencies"
    ];

    public Task<LaunchLogInfo?> GetLatestLogAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var log = GetLaunchLogFiles(instance)
            .Select(path => new FileInfo(path))
            .Where(file => file.Exists)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault();

        return Task.FromResult(log is null
            ? null
            : new LaunchLogInfo(log.FullName, log.LastWriteTime, log.Length));
    }

    public async Task<string> ReadLastLinesAsync(
        MinecraftInstance instance,
        int lineCount,
        CancellationToken cancellationToken = default)
    {
        var log = await GetLatestLogAsync(instance, cancellationToken);
        if (log is null)
        {
            return string.Empty;
        }

        var lines = await File.ReadAllLinesAsync(log.Path, cancellationToken);
        return string.Join(Environment.NewLine, lines.TakeLast(Math.Max(1, lineCount)));
    }

    public async Task<string> ReadLikelyErrorAsync(
        MinecraftInstance instance,
        int fallbackLineCount,
        CancellationToken cancellationToken = default)
    {
        var log = await GetLatestLogAsync(instance, cancellationToken);
        if (log is null)
        {
            return string.Empty;
        }

        var lines = await File.ReadAllLinesAsync(log.Path, cancellationToken);
        var firstMarkerIndex = Array.FindIndex(
            lines,
            line => ErrorMarkers.Any(marker => line.Contains(marker, StringComparison.OrdinalIgnoreCase)));
        if (firstMarkerIndex < 0)
        {
            return string.Join(Environment.NewLine, lines.TakeLast(Math.Max(1, fallbackLineCount)));
        }

        var start = Math.Max(0, firstMarkerIndex - 5);
        var end = Math.Min(lines.Length, firstMarkerIndex + 35);
        return string.Join(Environment.NewLine, lines[start..end]);
    }

    public async Task OpenLatestLogAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        var log = await GetLatestLogAsync(instance, cancellationToken)
                  ?? throw new InvalidOperationException($"No MinePortal launch log exists for {instance.Name}.");

        OpenPath(log.Path);
    }

    public async Task CopyTextAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var clipboard = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow
            ?.Clipboard;
        if (clipboard is null)
        {
            throw new InvalidOperationException("Clipboard is not available.");
        }

        await clipboard.SetTextAsync(text);
    }

    private static IEnumerable<string> GetLaunchLogFiles(MinecraftInstance instance)
    {
        if (string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            return [];
        }

        var logsDirectory = Path.Combine(instance.GameDirectory, "logs");
        return Directory.Exists(logsDirectory)
            ? Directory.EnumerateFiles(logsDirectory, "mineportal-launch-*.log", SearchOption.TopDirectoryOnly)
            : [];
    }

    private static void OpenPath(string path)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        };

        Process.Start(startInfo);
    }
}
