using System.Security.Cryptography;
using System.Text;
using MinePortal.Helpers;

namespace MinePortal.Services.Instances;

public sealed class InstanceIconCacheService(
    HttpClient httpClient,
    IAppDataPaths appDataPaths) : IInstanceIconCacheService
{
    private const int MaximumImageBytes = 8 * 1024 * 1024;
    private readonly SemaphoreSlim _downloadGate = new(4, 4);

    public async Task<string?> EnsureCachedAsync(
        string instanceId,
        string? iconUrl,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instanceId)
            || !Uri.TryCreate(iconUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        Directory.CreateDirectory(appDataPaths.IconsDirectory);
        var extension = GuessExtension(uri);
        var destination = Path.Combine(
            appDataPaths.IconsDirectory,
            $"{SanitizeFileToken(instanceId)}{extension}");

        if (File.Exists(destination) && new FileInfo(destination).Length > 0)
        {
            return destination;
        }

        await _downloadGate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(destination) && new FileInfo(destination).Length > 0)
            {
                return destination;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentLength is > MaximumImageBytes)
            {
                return null;
            }

            var contentType = response.Content.Headers.ContentType?.MediaType;
            extension = GuessExtension(uri, contentType);
            destination = Path.Combine(
                appDataPaths.IconsDirectory,
                $"{SanitizeFileToken(instanceId)}{extension}");

            var partialPath = $"{destination}.part-{Guid.NewGuid():N}";
            try
            {
                await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
                await using (var output = new FileStream(
                                   partialPath,
                                   FileMode.CreateNew,
                                   FileAccess.Write,
                                   FileShare.None,
                                   64 * 1024,
                                   useAsync: true))
                {
                    var buffer = new byte[64 * 1024];
                    long progressed = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                    {
                        progressed += read;
                        if (progressed > MaximumImageBytes)
                        {
                            return null;
                        }

                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    }
                }

                File.Move(partialPath, destination, overwrite: true);
                return destination;
            }
            finally
            {
                if (File.Exists(partialPath))
                {
                    File.Delete(partialPath);
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            _downloadGate.Release();
        }
    }

    private static string SanitizeFileToken(string instanceId)
    {
        var builder = new StringBuilder(instanceId.Length);
        foreach (var character in instanceId)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_');
        }

        var token = builder.ToString();
        if (token.Length == 0)
        {
            token = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instanceId)))[..16];
        }

        return token;
    }

    private static string GuessExtension(Uri uri, string? contentType = null)
    {
        if (!string.IsNullOrWhiteSpace(contentType))
        {
            if (contentType.Contains("png", StringComparison.OrdinalIgnoreCase))
            {
                return ".png";
            }

            if (contentType.Contains("jpeg", StringComparison.OrdinalIgnoreCase)
                || contentType.Contains("jpg", StringComparison.OrdinalIgnoreCase))
            {
                return ".jpg";
            }

            if (contentType.Contains("webp", StringComparison.OrdinalIgnoreCase))
            {
                return ".webp";
            }

            if (contentType.Contains("gif", StringComparison.OrdinalIgnoreCase))
            {
                return ".gif";
            }
        }

        var extension = Path.GetExtension(uri.AbsolutePath);
        if (!string.IsNullOrWhiteSpace(extension) && extension.Length is >= 2 and <= 5)
        {
            return extension.ToLowerInvariant();
        }

        return ".png";
    }
}
