using System.Collections.Concurrent;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace MinePortal.Services;

public sealed class RemoteImageService(HttpClient httpClient) : IRemoteImageService, IDisposable
{
    private const int MaximumImageBytes = 8 * 1024 * 1024;
    private readonly ConcurrentDictionary<string, Lazy<Task<IImage?>>> _images =
        new(StringComparer.OrdinalIgnoreCase);

    public async Task<IImage?> LoadAsync(
        string? imageUrl,
        CancellationToken cancellationToken = default)
    {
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
    }

    private async Task<IImage?> LoadCoreAsync(Uri uri)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                CancellationToken.None);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentLength is > MaximumImageBytes)
            {
                return null;
            }

            await using var input = await response.Content.ReadAsStreamAsync(CancellationToken.None);
            using var imageData = new MemoryStream();
            var buffer = new byte[64 * 1024];
            int bytesRead;
            while ((bytesRead = await input.ReadAsync(buffer, CancellationToken.None)) > 0)
            {
                if (imageData.Length + bytesRead > MaximumImageBytes)
                {
                    return null;
                }

                await imageData.WriteAsync(buffer.AsMemory(0, bytesRead), CancellationToken.None);
            }

            imageData.Position = 0;
            return new Bitmap(imageData);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
