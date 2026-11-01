using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class InstanceScreenshotService(IAppDataPaths appDataPaths) : IInstanceScreenshotService
{
    private const int ThumbnailMaxEdge = 256;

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

    public async Task<Bitmap?> GetThumbnailAsync(
        InstanceScreenshot screenshot,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(screenshot.Path))
        {
            return null;
        }

        var cacheDirectory = Path.Combine(appDataPaths.RootDirectory, "cache", "screenshots");
        Directory.CreateDirectory(cacheDirectory);
        var cacheKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(screenshot.Path))).ToLowerInvariant();
        var cachePath = Path.Combine(cacheDirectory, $"{cacheKey}.jpg");

        try
        {
            if (!File.Exists(cachePath)
                || File.GetLastWriteTimeUtc(cachePath) < File.GetLastWriteTimeUtc(screenshot.Path))
            {
                await Task.Run(() => WriteThumbnail(screenshot.Path, cachePath), cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            await using var stream = File.OpenRead(cachePath);
            return new Bitmap(stream);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            try
            {
                await using var stream = File.OpenRead(screenshot.Path);
                return Bitmap.DecodeToWidth(stream, ThumbnailMaxEdge);
            }
            catch
            {
                return null;
            }
        }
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

    private static void WriteThumbnail(string sourcePath, string destinationPath)
    {
        using var input = File.OpenRead(sourcePath);
        using var bitmap = Bitmap.DecodeToWidth(input, ThumbnailMaxEdge);
        var tempPath = destinationPath + $".part-{Guid.NewGuid():N}";
        try
        {
            bitmap.Save(tempPath, new JpegBitmapEncoderOptions { Quality = 85 });
            File.Move(tempPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // ignore
                }
            }
        }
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
