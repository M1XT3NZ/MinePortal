using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class InstanceImportExportServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ExportThenImport_RoundTripsInstanceAndGameFiles()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = new InstanceImportExportService(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "source-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "options.txt"), "fov:70");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "source-id",
                "Exported Pack",
                InstanceType.CurseForge,
                "1.21.1",
                "neoforge-21.1.1",
                null,
                DateTimeOffset.UtcNow,
                123,
                true,
                true)
            {
                GameDirectory = gameDirectory,
                JavaExecutablePath = @"C:\Java\bin\java.exe",
                CurseForgeProjectId = 10,
                CurseForgeFileId = 20,
                CurseForgeSlug = "exported-pack",
                CurseForgeManifestName = "Exported Pack",
                CurseForgeRequiredFileCount = 3
            });

        var archivePath = Path.Combine(_tempDirectory, "pack.mineportal.zip");
        await importExport.ExportAsync(source, archivePath);

        var imported = await importExport.ImportAsync(archivePath);

        Assert.NotEqual(source.Id, imported.Id);
        Assert.Equal(source.Name, imported.Name);
        Assert.Equal(source.MinecraftVersion, imported.MinecraftVersion);
        Assert.Equal(source.CurseForgeProjectId, imported.CurseForgeProjectId);
        Assert.Equal(string.Empty, imported.JavaExecutablePath);
        Assert.False(imported.HasUpdate);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "example.jar")));
        Assert.Equal("fov:70", await File.ReadAllTextAsync(Path.Combine(imported.GameDirectory, "options.txt")));
    }

    [Fact]
    public async Task Import_RejectsMissingSchema()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = new InstanceImportExportService(new InstanceService(new JsonFileStore(), paths), paths);
        var archivePath = Path.Combine(_tempDirectory, "bad.zip");
        Directory.CreateDirectory(_tempDirectory);
        System.IO.Compression.ZipFile.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(_tempDirectory, "empty")).FullName,
            archivePath);

        await Assert.ThrowsAsync<InvalidDataException>(() => importExport.ImportAsync(archivePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private sealed class TestAppDataPaths(string rootDirectory) : IAppDataPaths
    {
        public string RootDirectory { get; } = rootDirectory;

        public string ConfigDirectory { get; } = Path.Combine(rootDirectory, "config");

        public string InstancesDirectory { get; } = Path.Combine(rootDirectory, "instances");

        public string MinecraftDirectory { get; } = Path.Combine(rootDirectory, "minecraft");

        public string SettingsFilePath { get; } = Path.Combine(rootDirectory, "config", "settings.json");

        public string InstancesFilePath { get; } = Path.Combine(rootDirectory, "instances", "instances.json");

        public string AccountsFilePath { get; } = Path.Combine(rootDirectory, "config", "accounts.json");

        public string DownloadHistoryFilePath { get; } = Path.Combine(rootDirectory, "config", "download-history.json");
    }
}
