using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Instances;

public sealed class InstanceScreenshotServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task GetScreenshotsAsync_ReturnsEmptyWhenFolderMissing()
    {
        var service = new InstanceScreenshotService(new TestAppDataPaths(_tempDirectory));
        var instance = CreateInstance();

        var screenshots = await service.GetScreenshotsAsync(instance);

        Assert.Empty(screenshots);
    }

    [Fact]
    public async Task GetScreenshotsAsync_ReturnsEmptyWhenFolderHasNoImages()
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "screenshots"));
        await File.WriteAllTextAsync(Path.Combine(_tempDirectory, "screenshots", "notes.txt"), "not an image");
        var service = new InstanceScreenshotService(new TestAppDataPaths(_tempDirectory));

        var screenshots = await service.GetScreenshotsAsync(CreateInstance());

        Assert.Empty(screenshots);
    }

    [Fact]
    public async Task GetScreenshotsAsync_OrdersImagesByLastWriteTimeDescending()
    {
        var directory = Path.Combine(_tempDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        var older = Path.Combine(directory, "older.png");
        var newer = Path.Combine(directory, "newer.png");
        await File.WriteAllTextAsync(older, "old");
        await File.WriteAllTextAsync(newer, "new");
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddHours(-1));
        var service = new InstanceScreenshotService(new TestAppDataPaths(_tempDirectory));

        var screenshots = await service.GetScreenshotsAsync(CreateInstance());

        Assert.Equal(2, screenshots.Count);
        Assert.Equal(newer, screenshots[0].Path);
        Assert.Equal(older, screenshots[1].Path);
    }

    [Fact]
    public async Task GetScreenshotsAsync_RespectsCancellation()
    {
        var service = new InstanceScreenshotService(new TestAppDataPaths(_tempDirectory));
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.GetScreenshotsAsync(CreateInstance(), cancellationSource.Token));
    }

    [Fact]
    public async Task RevealAsync_ThrowsWhenScreenshotMissing()
    {
        var service = new InstanceScreenshotService(new TestAppDataPaths(_tempDirectory));
        var screenshot = new InstanceScreenshot(
            Path.Combine(_tempDirectory, "screenshots", "missing.png"),
            "missing.png",
            DateTimeOffset.UtcNow,
            0);

        await Assert.ThrowsAsync<FileNotFoundException>(() => service.RevealAsync(screenshot));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private MinecraftInstance CreateInstance() =>
        new(
            "test",
            "Test Instance",
            InstanceType.Vanilla,
            "1.21.1",
            null,
            null,
            null,
            0,
            true,
            false)
        {
            GameDirectory = _tempDirectory
        };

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
