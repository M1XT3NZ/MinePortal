using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class InstanceContentServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        "MinePortal.Tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task GetSnapshotAsync_FindsModsPacksAndWorlds()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        var resourcePacksDirectory = Path.Combine(instance.GameDirectory, "resourcepacks");
        var shaderPacksDirectory = Path.Combine(instance.GameDirectory, "shaderpacks");
        var savesDirectory = Path.Combine(instance.GameDirectory, "saves");
        Directory.CreateDirectory(modsDirectory);
        Directory.CreateDirectory(resourcePacksDirectory);
        Directory.CreateDirectory(shaderPacksDirectory);
        Directory.CreateDirectory(Path.Combine(savesDirectory, "My World"));

        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "alpha.jar"), "mod");
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "beta.jar.disabled"), "mod");
        await File.WriteAllTextAsync(Path.Combine(resourcePacksDirectory, "pack.zip"), "pack");
        await File.WriteAllTextAsync(Path.Combine(shaderPacksDirectory, "shader.zip.disabled"), "shader");

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));
        var snapshot = await service.GetSnapshotAsync(instance);

        Assert.Equal(1, snapshot.EnabledModCount);
        Assert.Equal(1, snapshot.DisabledModCount);
        Assert.Single(snapshot.ResourcePacks);
        Assert.Single(snapshot.ShaderPacks);
        Assert.Single(snapshot.Worlds);
        Assert.True(snapshot.InstanceSizeBytes > 0);
        Assert.Equal("alpha", snapshot.Mods.Single(mod => mod.IsEnabled).DisplayName);
        Assert.Equal("beta", snapshot.Mods.Single(mod => !mod.IsEnabled).DisplayName);
    }

    [Fact]
    public async Task GetSnapshotAsync_WhenIncludeSizesFalse_SkipsItemAndRootSizes()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "alpha.jar"), new string('x', 2048));

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));
        var snapshot = await service.GetSnapshotAsync(instance, includeSizes: false);

        Assert.Single(snapshot.Mods);
        Assert.Equal(0, snapshot.Mods[0].SizeBytes);
        Assert.Equal(0, snapshot.InstanceSizeBytes);
    }

    [Fact]
    public async Task GetSummaryAsync_ReturnsCountsWithoutItemLists()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        var resourcePacksDirectory = Path.Combine(instance.GameDirectory, "resourcepacks");
        var savesDirectory = Path.Combine(instance.GameDirectory, "saves");
        Directory.CreateDirectory(modsDirectory);
        Directory.CreateDirectory(resourcePacksDirectory);
        Directory.CreateDirectory(Path.Combine(savesDirectory, "My World"));

        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "alpha.jar"), "mod");
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "beta.jar.disabled"), "mod");
        await File.WriteAllTextAsync(Path.Combine(resourcePacksDirectory, "pack.zip"), "pack");

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));
        var summary = await service.GetSummaryAsync(instance);

        Assert.Equal(1, summary.EnabledModCount);
        Assert.Equal(1, summary.DisabledModCount);
        Assert.Equal(1, summary.ResourcePackCount);
        Assert.Equal(1, summary.WorldCount);
        Assert.True(summary.InstanceSizeBytes > 0);
    }

    [Fact]
    public async Task SetEnabledAsync_TogglesModFileAndRestoresIt()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        var modPath = Path.Combine(modsDirectory, "alpha.jar");
        await File.WriteAllTextAsync(modPath, "mod");

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));
        var item = (await service.GetSnapshotAsync(instance)).Mods.Single();

        await service.SetEnabledAsync(instance, item, enabled: false);
        Assert.False(File.Exists(modPath));
        Assert.True(File.Exists($"{modPath}.disabled"));

        var disabledItem = (await service.GetSnapshotAsync(instance)).Mods.Single();
        await service.SetEnabledAsync(instance, disabledItem, enabled: true);
        Assert.True(File.Exists(modPath));
        Assert.False(File.Exists($"{modPath}.disabled"));
    }

    [Fact]
    public async Task DeleteAsync_RemovesSelectedContent()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        var modPath = Path.Combine(modsDirectory, "alpha.jar");
        await File.WriteAllTextAsync(modPath, "mod");

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));
        var item = (await service.GetSnapshotAsync(instance)).Mods.Single();

        await service.DeleteAsync(instance, item);

        Assert.False(File.Exists(modPath));
    }

    [Fact]
    public async Task DeleteAsync_RejectsPathsOutsideTheInstance()
    {
        var instance = CreateInstance();
        Directory.CreateDirectory(instance.GameDirectory);
        var outsidePath = Path.Combine(_tempDirectory, "outside.jar");
        await File.WriteAllTextAsync(outsidePath, "outside");
        var item = new InstanceContentItem(
            "outside",
            "outside.jar",
            outsidePath,
            InstanceContentCategory.Mods,
            7,
            true,
            false);

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(instance, item));
        Assert.True(File.Exists(outsidePath));
    }

    [Fact]
    public async Task ImportFilesAsync_CopiesFilesWithCollisionRename()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "alpha.jar"), "existing");

        var incomingDirectory = Path.Combine(_tempDirectory, "incoming");
        Directory.CreateDirectory(incomingDirectory);
        var incomingPath = Path.Combine(incomingDirectory, "alpha.jar");
        await File.WriteAllTextAsync(incomingPath, "incoming");

        var service = new InstanceContentService(new TestAppDataPaths(_tempDirectory));
        var imported = await service.ImportFilesAsync(instance, InstanceContentCategory.Mods, [incomingPath]);

        Assert.Single(imported);
        Assert.True(File.Exists(imported[0]));
        Assert.NotEqual(incomingPath, imported[0]);
        Assert.Contains("alpha (1)", imported[0], StringComparison.Ordinal);
        Assert.Equal("existing", await File.ReadAllTextAsync(Path.Combine(modsDirectory, "alpha.jar")));
        Assert.Equal("incoming", await File.ReadAllTextAsync(imported[0]));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private MinecraftInstance CreateInstance()
    {
        return new MinecraftInstance(
            "test-instance",
            "Test instance",
            InstanceType.CurseForge,
            "1.21.1",
            "neoforge-21.1.90",
            null,
            null,
            0,
            true,
            false)
        {
            GameDirectory = Path.Combine(_tempDirectory, "instance")
        };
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
