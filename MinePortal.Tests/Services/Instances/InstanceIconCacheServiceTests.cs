using System.Net;
using MinePortal.Helpers;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class InstanceIconCacheServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task EnsureCachedAsync_DownloadsOnceAndReusesFile()
    {
        var handler = new CountingHandler(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new InstanceIconCacheService(new HttpClient(handler), paths);

        var first = await service.EnsureCachedAsync("instance-1", "https://cdn.example.com/pack.png");
        var second = await service.EnsureCachedAsync("instance-1", "https://cdn.example.com/pack.png");

        Assert.False(string.IsNullOrWhiteSpace(first));
        Assert.Equal(first, second);
        Assert.True(File.Exists(first));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task EnsureCachedAsync_ReturnsNullForInvalidUrl()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new InstanceIconCacheService(new HttpClient(new CountingHandler([])), paths);

        var path = await service.EnsureCachedAsync("instance-1", "not-a-url");

        Assert.Null(path);
        Assert.Equal(0, Directory.Exists(paths.IconsDirectory) ? Directory.GetFiles(paths.IconsDirectory).Length : 0);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private sealed class CountingHandler(byte[] payload) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(payload)
                {
                    Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png") }
                }
            });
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
