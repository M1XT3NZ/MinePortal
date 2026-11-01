using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class InstanceServerListServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        "MinePortal.Tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SaveAndLoad_RoundTripsServersThroughJsonAndDat()
    {
        Directory.CreateDirectory(_tempDirectory);
        var instance = new MinecraftInstance(
            "id",
            "Pack",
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

        var service = new InstanceServerListService();
        var servers = new[]
        {
            new InstanceServerEntry("Hypixel", "mc.hypixel.net"),
            new InstanceServerEntry("Local", "localhost:25565", HiddenAddress: true)
        };

        await service.SaveServersAsync(instance, servers);
        var loaded = await service.GetServersAsync(instance);

        Assert.Equal(2, loaded.Count);
        Assert.Equal("Hypixel", loaded[0].Name);
        Assert.Equal("mc.hypixel.net", loaded[0].Address);
        Assert.True(File.Exists(Path.Combine(_tempDirectory, "mineportal-servers.json")));
        Assert.True(File.Exists(Path.Combine(_tempDirectory, "servers.dat")));
    }

    [Fact]
    public void Read_SupportsUncompressedServersDat()
    {
        var path = Path.Combine(_tempDirectory, "servers.dat");
        Directory.CreateDirectory(_tempDirectory);
        MinecraftServersDat.Write(path, [new InstanceServerEntry("Test", "127.0.0.1")]);

        // Strip gzip and keep raw NBT payload for compatibility with uncompressed files.
        byte[] uncompressed;
        using (var file = File.OpenRead(path))
        using (var gzip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Decompress))
        using (var raw = new MemoryStream())
        {
            gzip.CopyTo(raw);
            uncompressed = raw.ToArray();
        }

        File.WriteAllBytes(path, uncompressed);

        var loaded = MinecraftServersDat.Read(path);
        Assert.Single(loaded);
        Assert.Equal("Test", loaded[0].Name);
        Assert.Equal("127.0.0.1", loaded[0].Address);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
