using System.Collections.Concurrent;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MinePortal.Helpers;

namespace MinePortal.Services.Ui;

public sealed class RemoteImageService(HttpClient httpClient) : IRemoteImageService, IDisposable
{
    private const int MaximumImageBytes = 8 * 1024 * 1024;
    private const int MaxConcurrentDownloads = 4;
    private readonly ConcurrentDictionary<string, Lazy<Task<IImage?>>> _images =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _downloadGate = new(MaxConcurrentDownloads, MaxConcurrentDownloads);

    public Task<IImage?> LoadAsync(string? imageUrl, CancellationToken cancellationToken = default) =>
        LoadAsync(imageUrl, localPath: null, cancellationToken);

    public async Task<IImage?> LoadAsync(
        string? imageUrl,
        string? localPath,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(localPath) && File.Exists(localPath))
        {
            var localKey = $"file:{Path.GetFullPath(localPath)}";
            var localTask = _images.GetOrAdd(
                localKey,
                _ => new Lazy<Task<IImage?>>(
                    () => LoadFromFileAsync(localPath),
                    LazyThreadSafetyMode.ExecutionAndPublication));

            var localImage = await localTask.Value.WaitAsync(cancellationToken);
            if (localImage is not null)
            {
                return localImage;
            }

            _images.TryRemove(localKey, out _);
        }

        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var cacheKey = uri.AbsoluteUri;
        var imageTask = _images.GetOrAdd(
            cacheKey,
            _ => new Lazy<Task<IImage?>>(
                () => LoadCoreAsync(uri),
                LazyThreadSafetyMode.ExecutionAndPublication));

        var image = await imageTask.Value.WaitAsync(cancellationToken);
        if (image is null)
        {
            _images.TryRemove(cacheKey, out _);
        }

        return image;
    }

    public void Dispose()
    {
        foreach (var imageTask in _images.Values)
        {
            if (!imageTask.IsValueCreated
                || !imageTask.Value.IsCompletedSuccessfully
                || imageTask.Value.Result is not IDisposable disposable)
            {
                continue;
            }

            disposable.Dispose();
        }

        _images.Clear();
        _downloadGate.Dispose();
    }

    private static async Task<IImage?> LoadFromFileAsync(string path)
    {
        try
        {
            await using var input = File.OpenRead(path);
            using var imageData = new MemoryStream();
            await input.CopyToAsync(imageData);
            if (imageData.Length is 0 or > MaximumImageBytes)
            {
                return null;
            }

            imageData.Position = 0;
            return new Bitmap(imageData);
        }
        catch
        {
            return null;
        }
    }

    private async Task<IImage?> LoadCoreAsync(Uri uri)
    {
        await _downloadGate.WaitAsync(CancellationToken.None);
        try
        {
            using var timeout = new CancellationTokenSource();
            timeout.CancelAfter(HttpRequestTimeouts.RemoteImage);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentLength is > MaximumImageBytes)
            {
                return null;
            }

            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var imageData = new MemoryStream();
            var buffer = new byte[64 * 1024];
            int bytesRead;
            while ((bytesRead = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                if (imageData.Length + bytesRead > MaximumImageBytes)
                {
                    return null;
                }

                await imageData.WriteAsync(buffer.AsMemory(0, bytesRead), timeout.Token);
            }

            imageData.Position = 0;
            return new Bitmap(imageData);
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            _downloadGate.Release();
        }
    }
}
