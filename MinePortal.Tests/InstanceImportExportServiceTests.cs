using System.IO.Compression;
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
    public async Task ExportPlainGameDirectory_ContainsMinecraftFolderWithoutInstanceJson()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = new InstanceImportExportService(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "plain-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "plain-id",
                "Plain Export",
                InstanceType.Vanilla,
                "1.21.1",
                null,
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory
            });

        var archivePath = Path.Combine(_tempDirectory, "game-only.zip");
        await importExport.ExportPlainGameDirectoryAsync(source, archivePath);

        using var archive = ZipFile.OpenRead(archivePath);
        Assert.Null(archive.GetEntry("instance.json"));
        Assert.NotNull(archive.GetEntry("minecraft/mods/example.jar"));
    }

    [Fact]
    public async Task ImportFromPrismFolder_CopiesGameFilesAndMetadata()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = new InstanceImportExportService(instanceService, paths);

        var prismFolder = Path.Combine(_tempDirectory, "prism-instance");
        Directory.CreateDirectory(Path.Combine(prismFolder, "minecraft", "mods"));
        await File.WriteAllTextAsync(Path.Combine(prismFolder, "minecraft", "mods", "dummy.jar"), "mod-bytes");
        await File.WriteAllTextAsync(
            Path.Combine(prismFolder, "instance.cfg"),
            """
            [General]
            name=Prism Test Pack
            MinMemAlloc=1024
            MaxMemAlloc=8192
            JvmArgs=-Xverify:none
            """);
        await File.WriteAllTextAsync(
            Path.Combine(prismFolder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" },
                { "uid": "net.fabricmc.fabric-loader", "version": "0.16.9" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(prismFolder);

        Assert.Equal("Prism Test Pack", imported.Name);
        Assert.Equal(InstanceType.Fabric, imported.Type);
        Assert.Equal("1.21.1", imported.MinecraftVersion);
        Assert.Equal("0.16.9", imported.ModLoaderVersion);
        Assert.Equal(1024, imported.MinimumRamMb);
        Assert.Equal(8192, imported.MaximumRamMb);
        Assert.Equal("-Xverify:none", imported.JvmArguments);
        Assert.Null(imported.IconPath);
        Assert.Equal(string.Empty, imported.JavaExecutablePath);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "dummy.jar")));
    }

    [Fact]
    public async Task ExportToPrismFolder_WritesCfgMmcPackAndMinecraftFiles()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = new InstanceImportExportService(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "export-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "export-id",
                "Export To Prism",
                InstanceType.Forge,
                "1.20.1",
                "47.3.0",
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory,
                MinimumRamMb = 512,
                MaximumRamMb = 4096,
                JvmArguments = "-XX:+UseG1GC"
            });

        var destinationFolder = Path.Combine(_tempDirectory, "prism-export");
        await importExport.ExportToPrismFolderAsync(source, destinationFolder);

        Assert.True(File.Exists(Path.Combine(destinationFolder, "instance.cfg")));
        Assert.True(File.Exists(Path.Combine(destinationFolder, "mmc-pack.json")));
        Assert.Equal("mod-bytes", await File.ReadAllTextAsync(Path.Combine(destinationFolder, "minecraft", "mods", "example.jar")));

        var cfg = await File.ReadAllTextAsync(Path.Combine(destinationFolder, "instance.cfg"));
        Assert.Contains("name=Export To Prism", cfg, StringComparison.Ordinal);
        Assert.Contains("MinMemAlloc=512", cfg, StringComparison.Ordinal);
        Assert.Contains("MaxMemAlloc=4096", cfg, StringComparison.Ordinal);
        Assert.Contains("JvmArgs=-XX:+UseG1GC", cfg, StringComparison.Ordinal);

        var mmcPack = await File.ReadAllTextAsync(Path.Combine(destinationFolder, "mmc-pack.json"));
        Assert.Contains("\"uid\": \"net.minecraft\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"1.20.1\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains("\"uid\": \"net.minecraftforge\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"47.3.0\"", mmcPack, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportFromPrismFolder_RejectsMissingPrismManifest()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = new InstanceImportExportService(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "incomplete");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), "name=Missing Pack");

        await Assert.ThrowsAsync<InvalidDataException>(() => importExport.ImportFromPrismFolderAsync(folder));
    }

    [Fact]
    public async Task ImportAsync_RejectsMissingSchema()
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

        public string PluginsDirectory { get; } = Path.Combine(rootDirectory, "plugins");

        public string IconsDirectory { get; } = Path.Combine(rootDirectory, "cache", "icons");
    }
}
