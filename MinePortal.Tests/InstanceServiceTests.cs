using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.Tests;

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
