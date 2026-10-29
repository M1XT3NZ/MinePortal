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
    }
}
