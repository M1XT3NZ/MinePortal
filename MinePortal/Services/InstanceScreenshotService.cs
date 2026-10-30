using System.Diagnostics;
using System.Runtime.InteropServices;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class InstanceScreenshotService : IInstanceScreenshotService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"
    };

    public Task<IReadOnlyList<InstanceScreenshot>> GetScreenshotsAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = Path.Combine(instance.GameDirectory, "screenshots");
            if (!Directory.Exists(directory))
            {
                return (IReadOnlyList<InstanceScreenshot>)[];
            }

            return Directory.EnumerateFiles(directory)
                .Where(path => ImageExtensions.Contains(Path.GetExtension(path)))
                .Select(path =>
                {
                    var info = new FileInfo(path);
                    return new InstanceScreenshot(
                        info.FullName,
                        info.Name,
                        info.LastWriteTimeUtc,
                        info.Length);
                })
                .OrderByDescending(item => item.TakenAt)
                .ToList();
        }, cancellationToken);
    }

    public Task RevealAsync(InstanceScreenshot screenshot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(screenshot.Path))
        {
            throw new FileNotFoundException("Screenshot file was not found.", screenshot.Path);
        }

        OpenPath(screenshot.Path);
        return Task.CompletedTask;
    }

    public Task OpenScreenshotsFolderAsync(MinecraftInstance instance, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Path.Combine(instance.GameDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        OpenPath(directory);
        return Task.CompletedTask;
    }

    private static void OpenPath(string path)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo("explorer", $"\"{path}\"") { UseShellExecute = true });
            return;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", path);
            return;
        }

        Process.Start("xdg-open", path);
    }
}
