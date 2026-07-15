using System.Text.Json;
using System.Text.Json.Serialization;

namespace MinePortal.Helpers;

public interface IJsonFileStore
{
    Task<T> ReadAsync<T>(string filePath, Func<T> fallbackFactory, CancellationToken cancellationToken = default);

    Task WriteAsync<T>(string filePath, T value, CancellationToken cancellationToken = default);
}

public sealed class JsonFileStore : IJsonFileStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<T> ReadAsync<T>(string filePath, Func<T> fallbackFactory, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
        {
            return fallbackFactory();
        }

        try
        {
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 16 * 1024,
                useAsync: true);

            var value = await JsonSerializer.DeserializeAsync<T>(stream, SerializerOptions, cancellationToken);
            return value ?? fallbackFactory();
        }
        catch (JsonException)
        {
            await BackupCorruptFileAsync(filePath, cancellationToken);
            return fallbackFactory();
        }
    }

    public async Task WriteAsync<T>(string filePath, T value, CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryFilePath = $"{filePath}.{Guid.NewGuid():N}.tmp";

        await using (var stream = new FileStream(
                         temporaryFilePath,
                         FileMode.CreateNew,
                         FileAccess.Write,
                         FileShare.None,
                         bufferSize: 16 * 1024,
                         useAsync: true))
        {
            await JsonSerializer.SerializeAsync(stream, value, SerializerOptions, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        File.Move(temporaryFilePath, filePath, overwrite: true);
    }

    private static Task BackupCorruptFileAsync(string filePath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var backupFilePath = $"{filePath}.corrupt-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}";
        File.Move(filePath, backupFilePath, overwrite: false);

        return Task.CompletedTask;
    }
}
