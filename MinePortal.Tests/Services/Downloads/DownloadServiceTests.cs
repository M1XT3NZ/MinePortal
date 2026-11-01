using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Downloads;

public sealed class DownloadServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task CompleteOperation_PersistsUsefulHistoryAndClearsLiveQueue()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);
        var handle = service.StartOperation("Install Pack", "Starting.", persistToHistory: true);

        service.CompleteOperation(handle.Id, "Pack installed.");

        Assert.Empty(await service.GetQueueAsync());

        await WaitForHistoryCountAsync(service, 1);
        await WaitForFileAsync(paths.DownloadHistoryFilePath);

        var history = await service.GetHistoryAsync();
        Assert.Single(history);
        Assert.Equal("Install Pack", history[0].Name);
        Assert.Equal(DownloadStatus.Completed, history[0].Status);
        Assert.Equal("Pack installed.", history[0].Summary);

        var reloaded = new DownloadService(new JsonFileStore(), paths);
        var reloadedHistory = await reloaded.GetHistoryAsync();
        Assert.Single(reloadedHistory);
        Assert.Equal(handle.Id, reloadedHistory[0].Id);
    }

    [Fact]
    public async Task CompleteOperation_DoesNotPersistEphemeralOperations()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);
        var handle = service.StartOperation("Launch Test", "Preparing.", persistToHistory: false);

        service.CompleteOperation(handle.Id, "Started.");

        Assert.Empty(await service.GetQueueAsync());
        Assert.Empty(await service.GetHistoryAsync());
        await Task.Delay(100);
        Assert.False(File.Exists(paths.DownloadHistoryFilePath));
    }

    [Fact]
    public async Task History_IsCappedAndClearable()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);

        for (var index = 0; index < DownloadService.MaxHistoryEntries + 5; index++)
        {
            var handle = service.StartOperation($"Install {index}", "Starting.", persistToHistory: true);
            service.CompleteOperation(handle.Id, $"Done {index}.");
            var expectedCount = Math.Min(index + 1, DownloadService.MaxHistoryEntries);
            await WaitForHistoryCountAsync(service, expectedCount);
        }

        await WaitForFileAsync(paths.DownloadHistoryFilePath);

        var history = await service.GetHistoryAsync();
        Assert.Equal(DownloadService.MaxHistoryEntries, history.Count);
        Assert.Equal($"Install {DownloadService.MaxHistoryEntries + 4}", history[0].Name);

        await service.ClearHistoryAsync();
        Assert.Empty(await service.GetHistoryAsync());

        var reloaded = new DownloadService(new JsonFileStore(), paths);
        Assert.Empty(await reloaded.GetHistoryAsync());
    }

    [Fact]
    public async Task CancelAsync_CancelsTokenSoCallersCanDropPartialFiles()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);
        var handle = service.StartOperation("Install Pack", "Starting.", persistToHistory: true);
        Directory.CreateDirectory(_tempDirectory);
        var partialPath = Path.Combine(_tempDirectory, "pack.jar.part");
        await File.WriteAllTextAsync(partialPath, "partial-bytes");

        Assert.False(handle.CancellationToken.IsCancellationRequested);

        await service.CancelAsync(handle.Id);

        Assert.True(handle.CancellationToken.IsCancellationRequested);
        var queue = await service.GetQueueAsync();
        Assert.Single(queue);
        Assert.Equal(DownloadStatus.Cancelled, queue[0].Status);

        if (handle.CancellationToken.IsCancellationRequested && File.Exists(partialPath))
        {
            File.Delete(partialPath);
        }

        Assert.False(File.Exists(partialPath));
        Assert.False(File.Exists(Path.Combine(_tempDirectory, "pack.jar")));
    }

    [Fact]
    public async Task CancelOperation_PersistsCancelledUsefulHistory()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);
        var handle = service.StartOperation("Repair Pack", "Repairing.", persistToHistory: true);

        service.CancelOperation(handle.Id, "Repair cancelled.");

        Assert.Empty(await service.GetQueueAsync());
        await WaitForHistoryCountAsync(service, 1);
        await WaitForFileAsync(paths.DownloadHistoryFilePath);

        var history = await service.GetHistoryAsync();
        Assert.Equal(DownloadStatus.Cancelled, history[0].Status);
        Assert.Equal("Repair cancelled.", history[0].Summary);
    }

    [Fact]
    public async Task FailOperation_PersistsFailedUsefulHistory()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);
        var handle = service.StartOperation("Install Pack", "Starting.", persistToHistory: true);

        service.FailOperation(handle.Id, "Network error.");

        Assert.Empty(await service.GetQueueAsync());
        await WaitForHistoryCountAsync(service, 1);

        var history = await service.GetHistoryAsync();
        Assert.Equal(DownloadStatus.Failed, history[0].Status);
        Assert.Equal("Network error.", history[0].Summary);
    }

    [Fact]
    public async Task StartOperation_LinkedCancellationTokenCancelsWhenParentTokenCancelled()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new DownloadService(new JsonFileStore(), paths);
        using var parentSource = new CancellationTokenSource();
        var handle = service.StartOperation("Install Pack", "Starting.", parentSource.Token, persistToHistory: true);

        await parentSource.CancelAsync();

        Assert.True(handle.CancellationToken.IsCancellationRequested);
    }

    public void Dispose()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                if (Directory.Exists(_tempDirectory))
                {
                    Directory.Delete(_tempDirectory, recursive: true);
                }

                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
        }
    }

    private static async Task WaitForHistoryCountAsync(DownloadService service, int count, int timeoutMs = 3000)
    {
        await WaitForAsync(async () => (await service.GetHistoryAsync()).Count == count, timeoutMs);
    }

    private static async Task WaitForFileAsync(string filePath, int timeoutMs = 3000)
    {
        await WaitForAsync(
            () => Task.FromResult(File.Exists(filePath) && !Directory.GetFiles(Path.GetDirectoryName(filePath)!, "*.tmp").Any()),
            timeoutMs);
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition, int timeoutMs = 3000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.Fail("Timed out waiting for download history persistence.");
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
