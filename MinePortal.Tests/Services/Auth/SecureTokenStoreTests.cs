using System.Text;
using MinePortal.Helpers;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class SecureTokenStoreTests : IDisposable
{
    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    public SecureTokenStoreTests()
    {
        Environment.SetEnvironmentVariable("MINEPORTAL_FORCE_PORTABLE_TOKEN_STORE", "1");
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("MINEPORTAL_FORCE_PORTABLE_TOKEN_STORE", null);
        try
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public async Task RoundTrip_SetGetDelete_WorksUnderTempDataDir()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var store = new SecureTokenStore(paths);
        var payload = Encoding.UTF8.GetBytes("session-token-value");

        await store.WriteAsync("account-a", payload);
        var loaded = await store.ReadAsync("account-a");
        Assert.NotNull(loaded);
        Assert.Equal(payload, loaded);

        await store.DeleteAsync("account-a");
        Assert.Null(await store.ReadAsync("account-a"));
    }

    private sealed class TestAppDataPaths(string rootDirectory) : IAppDataPaths
    {
        public string RootDirectory { get; } = rootDirectory;

        public string ConfigDirectory => Path.Combine(RootDirectory, "config");

        public string InstancesDirectory => Path.Combine(RootDirectory, "instances");

        public string MinecraftDirectory => Path.Combine(RootDirectory, "minecraft");

        public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");

        public string InstancesFilePath => Path.Combine(InstancesDirectory, "instances.json");

        public string AccountsFilePath => Path.Combine(ConfigDirectory, "accounts.json");

        public string DownloadHistoryFilePath => Path.Combine(ConfigDirectory, "download-history.json");

        public string PluginsDirectory => Path.Combine(RootDirectory, "plugins");

        public string IconsDirectory => Path.Combine(RootDirectory, "cache", "icons");
    }
}
