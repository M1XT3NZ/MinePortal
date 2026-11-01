using System.Security.Cryptography;
using System.Text;
using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Auth;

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

    [Fact]
    public async Task ReadAsync_CorruptPayload_ReturnsNullAndDeletesFile()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var store = new SecureTokenStore(paths);
        var payload = Encoding.UTF8.GetBytes("session-token-value");
        await store.WriteAsync("account-a", payload);

        var secureDirectory = Path.Combine(paths.ConfigDirectory, "secure");
        var storedFile = Directory.GetFiles(secureDirectory, "*.bin").Single();
        await File.WriteAllBytesAsync(storedFile, [0x00, 0x01, 0x02]);

        Assert.Null(await store.ReadAsync("account-a"));
        Assert.False(File.Exists(storedFile));
    }

    [Fact]
    public async Task ReadAsync_LegacyPortablePayload_StillDecrypts()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var store = new SecureTokenStore(paths);
        var payload = Encoding.UTF8.GetBytes("legacy-session");

        var secureDirectory = Path.Combine(paths.ConfigDirectory, "secure");
        Directory.CreateDirectory(secureDirectory);
        var keyHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes("account-legacy".Trim().ToLowerInvariant())))[..32];
        var path = Path.Combine(secureDirectory, $"{keyHash}.bin");
        await File.WriteAllBytesAsync(path, ProtectLegacyPortable(payload));

        var loaded = await store.ReadAsync("account-legacy");
        Assert.Equal(payload, loaded);
    }

    [Fact]
    public async Task WriteAsync_UsesMpstMagicHeader()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var store = new SecureTokenStore(paths);
        await store.WriteAsync("account-a", Encoding.UTF8.GetBytes("x"));

        var storedFile = Directory.GetFiles(Path.Combine(paths.ConfigDirectory, "secure"), "*.bin").Single();
        var bytes = await File.ReadAllBytesAsync(storedFile);
        Assert.Equal([(byte)'M', (byte)'P', (byte)'S', (byte)'T', 1], bytes[..5]);
    }

    private static byte[] ProtectLegacyPortable(byte[] data)
    {
        var material = Encoding.UTF8.GetBytes(
            $"{Constants.ApplicationName}|{Environment.UserName}|{Environment.MachineName}|mineportal-secure-v1");
        var key = SHA256.HashData(material);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[data.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, data, cipher, tag);

        var payload = new byte[1 + nonce.Length + tag.Length + cipher.Length];
        payload[0] = 1;
        Buffer.BlockCopy(nonce, 0, payload, 1, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, 1 + nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, payload, 1 + nonce.Length + tag.Length, cipher.Length);
        return payload;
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

        public string IconsDirectory => Path.Combine(RootDirectory, "cache", "icons");
    }
}
