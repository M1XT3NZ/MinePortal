using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Instances;

public sealed class InstanceServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task UpdateCurseForgeMetadataAsync_UpdatesFileManifestAndUpdateState()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateCurseForgeInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = Path.Combine(_tempDirectory, "pack")
            },
            "neoforge-21.1.234",
            925200,
            8323938,
            "pack",
            "Pack",
            400,
            "https://example.com/icon.png");
        Assert.Equal("https://example.com/icon.png", created.IconUrl);
        await service.SetInstanceUpdateStateAsync(created.Id, true);

        var updated = await service.UpdateCurseForgeMetadataAsync(
            created.Id,
            9000000,
            "Pack Updated",
            421,
            "1.21.1",
            "neoforge-21.1.240",
            hasUpdate: false);

        Assert.Equal(9000000, updated.CurseForgeFileId);
        Assert.Equal("Pack Updated", updated.CurseForgeManifestName);
        Assert.Equal(421, updated.CurseForgeRequiredFileCount);
        Assert.Equal("neoforge-21.1.240", updated.ModLoaderVersion);
        Assert.False(updated.HasUpdate);
    }

    [Fact]
    public async Task UpdateModrinthMetadataAsync_UpdatesVersionAndUpdateState()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateModrinthInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "MR Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = Path.Combine(_tempDirectory, "mr-pack")
            },
            "neoforge-21.1.234",
            "project-abc",
            "version-old",
            "mr-pack",
            "https://example.com/mr.png");
        await service.SetInstanceUpdateStateAsync(created.Id, true);

        var updated = await service.UpdateModrinthMetadataAsync(
            created.Id,
            "version-new",
            "1.21.1",
            "neoforge-21.1.240",
            hasUpdate: false);

        Assert.Equal("version-new", updated.ModrinthVersionId);
        Assert.Equal("neoforge-21.1.240", updated.ModLoaderVersion);
        Assert.False(updated.HasUpdate);
        Assert.Equal("project-abc", updated.ModrinthProjectId);
    }

    [Fact]
    public async Task CreateModLoaderInstanceAsync_PersistsLoaderTypeAndVersion()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateModLoaderInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Fabric test",
                MinecraftVersion = "1.21.1",
                GameDirectory = Path.Combine(_tempDirectory, "fabric")
            },
            InstanceType.Fabric,
            "fabric-0.16.9");

        Assert.Equal(InstanceType.Fabric, created.Type);
        Assert.Equal("fabric-0.16.9", created.ModLoaderVersion);
    }

    [Fact]
    public async Task UpdateInstanceAsync_UpdatesLoaderFieldsForNonModpackInstances()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateVanillaInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Upgrade me",
                MinecraftVersion = "1.21.1",
                GameDirectory = Path.Combine(_tempDirectory, "upgrade")
            });

        var updated = await service.UpdateInstanceAsync(
            created.Id,
            new MinecraftInstanceConfiguration
            {
                Name = created.Name,
                MinecraftVersion = created.MinecraftVersion,
                GameDirectory = created.GameDirectory,
                InstanceType = InstanceType.Forge,
                ModLoaderVersion = "forge-51.0.33"
            });

        Assert.Equal(InstanceType.Forge, updated.Type);
        Assert.Equal("forge-51.0.33", updated.ModLoaderVersion);
    }

    [Fact]
    public async Task SetInstanceIconAsync_PersistsUrlAndPath()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateCurseForgeInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = Path.Combine(_tempDirectory, "pack-icon")
            },
            "neoforge-21.1.234",
            925200,
            8323938,
            "pack",
            "Pack",
            400,
            "https://example.com/icon.png");

        var iconPath = Path.Combine(_tempDirectory, "cache", "icons", $"{created.Id}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(iconPath)!);
        await File.WriteAllBytesAsync(iconPath, [0x89, 0x50, 0x4E, 0x47]);

        var updated = await service.SetInstanceIconAsync(
            created.Id,
            "https://example.com/icon.png",
            iconPath);

        Assert.Equal("https://example.com/icon.png", updated.IconUrl);
        Assert.Equal(iconPath, updated.IconPath);

        var reloaded = (await service.GetInstancesAsync()).Single(instance => instance.Id == created.Id);
        Assert.Equal(iconPath, reloaded.IconPath);
    }

    [Fact]
    public async Task DeleteInstanceAsync_RemovesRegistryAndManagedFiles()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new InstanceService(new JsonFileStore(), paths);
        var created = await service.CreateVanillaInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Delete me",
                MinecraftVersion = "1.21.1"
            });

        Directory.CreateDirectory(created.GameDirectory);
        var marker = Path.Combine(created.GameDirectory, "marker.txt");
        await File.WriteAllTextAsync(marker, "gone");

        var iconPath = Path.Combine(paths.IconsDirectory, $"{created.Id}.png");
        Directory.CreateDirectory(paths.IconsDirectory);
        await File.WriteAllBytesAsync(iconPath, [1, 2, 3]);
        await service.SetInstanceIconAsync(created.Id, null, iconPath);

        Assert.True(Directory.Exists(created.GameDirectory));
        Assert.True(File.Exists(iconPath));

        await service.DeleteInstanceAsync(created.Id);

        var remaining = await service.GetInstancesAsync();
        Assert.DoesNotContain(remaining, instance => instance.Id == created.Id);
        Assert.False(Directory.Exists(created.GameDirectory));
        Assert.False(File.Exists(iconPath));
    }

    [Fact]
    public async Task MarkInstanceLaunchedAsync_SetsLastPlayed()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateVanillaInstanceAsync("Play", "1.21.1");
        var launchedAt = DateTimeOffset.Parse("2026-01-15T12:00:00Z");

        var updated = await service.MarkInstanceLaunchedAsync(created.Id, launchedAt);

        Assert.Equal(launchedAt, updated.LastPlayed);
        Assert.Equal(0, updated.TotalPlayTimeSeconds);
    }

    [Fact]
    public async Task RecordPlaySessionAsync_AccumulatesPlayTimeAndIgnoresShortSessions()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateVanillaInstanceAsync("Play", "1.21.1");
        var endedAt = DateTimeOffset.Parse("2026-01-15T13:00:00Z");

        var ignored = await service.RecordPlaySessionAsync(created.Id, TimeSpan.FromSeconds(3), endedAt);
        Assert.Equal(0, ignored.TotalPlayTimeSeconds);
        Assert.Equal(endedAt, ignored.LastPlayed);

        var recorded = await service.RecordPlaySessionAsync(created.Id, TimeSpan.FromMinutes(12.5), endedAt.AddMinutes(20));
        Assert.Equal(750, recorded.TotalPlayTimeSeconds);

        var again = await service.RecordPlaySessionAsync(created.Id, TimeSpan.FromMinutes(5), endedAt.AddHours(1));
        Assert.Equal(1050, again.TotalPlayTimeSeconds);
    }

    [Fact]
    public async Task DuplicateInstanceAsync_ResetsPlayTime()
    {
        var service = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var created = await service.CreateVanillaInstanceAsync("Play", "1.21.1");
        await service.RecordPlaySessionAsync(created.Id, TimeSpan.FromHours(2), DateTimeOffset.UtcNow);

        var copy = await service.DuplicateInstanceAsync(created.Id);

        Assert.Null(copy.LastPlayed);
        Assert.Equal(0, copy.TotalPlayTimeSeconds);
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

        public string IconsDirectory { get; } = Path.Combine(rootDirectory, "cache", "icons");
    }
}
