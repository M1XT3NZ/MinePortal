using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class InstanceImportExportService(
    IInstanceService instanceService,
    IAppDataPaths appDataPaths) : IInstanceImportExportService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task ExportAsync(
        MinecraftInstance instance,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("Destination path is required.", nameof(destinationPath));
        }

        if (string.IsNullOrWhiteSpace(instance.GameDirectory) || !Directory.Exists(instance.GameDirectory))
        {
            throw new DirectoryNotFoundException($"The game directory for '{instance.Name}' was not found.");
        }

        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        var temporaryPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp.zip";
        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }

                using var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create);
                var document = new InstanceExportDocument
                {
                    FormatVersion = InstanceExportDocument.CurrentFormatVersion,
                    Instance = instance
                };

                var entry = archive.CreateEntry("instance.json", CompressionLevel.Optimal);
                using (var stream = entry.Open())
                {
                    JsonSerializer.Serialize(stream, document, SerializerOptions);
                }

                foreach (var filePath in Directory.EnumerateFiles(instance.GameDirectory, "*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var relativePath = Path.GetRelativePath(instance.GameDirectory, filePath);
                    var archivePath = Path.Combine("minecraft", relativePath).Replace('\\', '/');
                    archive.CreateEntryFromFile(filePath, archivePath, CompressionLevel.Optimal);
                }
            }, cancellationToken);

            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task<MinecraftInstance> ImportAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
        {
            throw new FileNotFoundException("The instance archive was not found.", archivePath);
        }

        var extractRoot = Path.Combine(Path.GetTempPath(), "MinePortal", "import", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extractRoot);

        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ZipFile.ExtractToDirectory(archivePath, extractRoot);
            }, cancellationToken);

            var documentPath = Path.Combine(extractRoot, "instance.json");
            if (!File.Exists(documentPath))
            {
                throw new InvalidDataException("The archive is missing instance.json.");
            }

            await using var stream = File.OpenRead(documentPath);
            var document = await JsonSerializer.DeserializeAsync<InstanceExportDocument>(stream, SerializerOptions, cancellationToken)
                           ?? throw new InvalidDataException("The archive instance.json could not be read.");

            if (document.FormatVersion != InstanceExportDocument.CurrentFormatVersion)
            {
                throw new InvalidDataException(
                    $"Unsupported instance archive format version '{document.FormatVersion}'.");
            }

            if (document.Instance is null
                || string.IsNullOrWhiteSpace(document.Instance.Name)
                || string.IsNullOrWhiteSpace(document.Instance.MinecraftVersion))
            {
                throw new InvalidDataException("The archive instance metadata is incomplete.");
            }

            var sourceGameDirectory = Path.Combine(extractRoot, "minecraft");
            if (!Directory.Exists(sourceGameDirectory))
            {
                throw new InvalidDataException("The archive is missing the minecraft/ game directory.");
            }

            var importedId = Guid.NewGuid().ToString("N");
            var destinationGameDirectory = Path.Combine(appDataPaths.InstancesDirectory, importedId);
            Directory.CreateDirectory(appDataPaths.InstancesDirectory);

            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                CopyDirectory(sourceGameDirectory, destinationGameDirectory, cancellationToken);
            }, cancellationToken);

            var imported = document.Instance with
            {
                Id = importedId,
                LastPlayed = null,
                HasUpdate = false,
                IsInstalled = true,
                IconPath = null,
                GameDirectory = destinationGameDirectory,
                JavaExecutablePath = string.Empty
            };

            return await instanceService.RegisterImportedInstanceAsync(imported, cancellationToken);
        }
        finally
        {
            try
            {
                if (Directory.Exists(extractRoot))
                {
                    Directory.Delete(extractRoot, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of temporary extract directory.
            }
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relative));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, file);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }
}
