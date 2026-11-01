
namespace MinePortal.Tests.Services.Launch;

public sealed class LaunchLogServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task GetLatestLogAsync_ReturnsNewestMinePortalLaunchLog()
    {
        var instance = CreateInstance();
        var logsDirectory = Path.Combine(_tempDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);
        var older = Path.Combine(logsDirectory, "mineportal-launch-20260716-100000-Test.log");
        var newer = Path.Combine(logsDirectory, "mineportal-launch-20260716-110000-Test.log");
        await File.WriteAllTextAsync(older, "older");
        await File.WriteAllTextAsync(newer, "newer");
        File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddMinutes(-5));
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow);

        var service = new LaunchLogService();

        var log = await service.GetLatestLogAsync(instance);

        Assert.NotNull(log);
        Assert.Equal(newer, log.Path);
    }

    [Fact]
    public async Task ReadLikelyErrorAsync_ReturnsContextAroundFirstErrorMarker()
    {
        var instance = CreateInstance();
        var logsDirectory = Path.Combine(_tempDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);
        await File.WriteAllLinesAsync(
            Path.Combine(logsDirectory, "mineportal-launch-20260716-110000-Test.log"),
            [
                "line 1",
                "line 2",
                "line 3",
                "line 4",
                "line 5",
                "line 6",
                "Caused by: java.lang.RuntimeException",
                "line 8",
                "line 9"
            ]);

        var service = new LaunchLogService();

        var text = await service.ReadLikelyErrorAsync(instance, 3);

        Assert.Contains("Caused by: java.lang.RuntimeException", text);
        Assert.Contains("line 2", text);
        Assert.Contains("line 9", text);
    }

    [Fact]
    public async Task ReadLastLinesAsync_ReturnsRequestedTail()
    {
        var instance = CreateInstance();
        var logsDirectory = Path.Combine(_tempDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);
        await File.WriteAllLinesAsync(
            Path.Combine(logsDirectory, "mineportal-launch-20260716-120000-Test.log"),
            ["line 1", "line 2", "line 3", "line 4"]);

        var service = new LaunchLogService();

        var text = await service.ReadLastLinesAsync(instance, 2);

        Assert.DoesNotContain("line 1", text);
        Assert.DoesNotContain("line 2", text);
        Assert.Contains("line 3", text);
        Assert.Contains("line 4", text);
    }

    [Fact]
    public async Task GetLatestLogAsync_ReturnsNullWhenGameDirectoryMissing()
    {
        var instance = new MinecraftInstance(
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
            GameDirectory = string.Empty
        };
        var service = new LaunchLogService();

        Assert.Null(await service.GetLatestLogAsync(instance));
    }

    [Fact]
    public async Task GetLatestLogAsync_ReturnsNullWhenLogsDirectoryMissing()
    {
        var service = new LaunchLogService();

        Assert.Null(await service.GetLatestLogAsync(CreateInstance()));
    }

    [Fact]
    public async Task GetLatestLogAsync_IgnoresNonMinePortalLaunchLogs()
    {
        var instance = CreateInstance();
        var logsDirectory = Path.Combine(_tempDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);
        await File.WriteAllTextAsync(Path.Combine(logsDirectory, "latest.log"), "vanilla log");

        var service = new LaunchLogService();

        Assert.Null(await service.GetLatestLogAsync(instance));
    }

    [Fact]
    public async Task ReadLastLinesAsync_ReturnsEmptyWhenNoLogExists()
    {
        var service = new LaunchLogService();

        var text = await service.ReadLastLinesAsync(CreateInstance(), 5);

        Assert.Equal(string.Empty, text);
    }

    [Fact]
    public async Task ReadLikelyErrorAsync_ReturnsFallbackTailWhenNoMarkers()
    {
        var instance = CreateInstance();
        var logsDirectory = Path.Combine(_tempDirectory, "logs");
        Directory.CreateDirectory(logsDirectory);
        await File.WriteAllLinesAsync(
            Path.Combine(logsDirectory, "mineportal-launch-20260716-130000-Test.log"),
            ["alpha", "beta", "gamma", "delta"]);

        var service = new LaunchLogService();

        var text = await service.ReadLikelyErrorAsync(instance, fallbackLineCount: 2);

        Assert.Contains("gamma", text);
        Assert.Contains("delta", text);
        Assert.DoesNotContain("alpha", text);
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
    }
}
