using System.Text.Json;
using System.Text.Json.Serialization;
using MinePortal.Models;

namespace MinePortal.Tests;

public sealed class MinecraftInstanceSerializationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void Deserialize_OldInstanceJson_DefaultsNewCurseForgeFields()
    {
        const string json = """
                            {
                              "id": "old",
                              "name": "Old Pack",
                              "type": "CurseForge",
                              "minecraftVersion": "1.21.1",
                              "modLoaderVersion": "neoforge-21.1.234",
                              "iconPath": null,
                              "lastPlayed": null,
                              "sizeBytes": 0,
                              "isInstalled": true,
                              "hasUpdate": false,
                              "gameDirectory": "/tmp/old-pack"
                            }
                            """;

        var instance = JsonSerializer.Deserialize<MinecraftInstance>(json, JsonOptions);

        Assert.NotNull(instance);
        Assert.Equal(0, instance.CurseForgeProjectId);
        Assert.Equal(0, instance.CurseForgeFileId);
        Assert.Equal(string.Empty, instance.CurseForgeSlug);
        Assert.Equal(string.Empty, instance.CurseForgeManifestName);
        Assert.Equal(0, instance.CurseForgeRequiredFileCount);
        Assert.Null(instance.IconUrl);
    }

    [Fact]
    public void Serialize_CurseForgeMetadata_RoundTrips()
    {
        var instance = new MinecraftInstance(
            "cf",
            "Pack",
            InstanceType.CurseForge,
            "1.21.1",
            "neoforge-21.1.234",
            null,
            null,
            0,
            true,
            false)
        {
            GameDirectory = "/tmp/pack",
            CurseForgeProjectId = 925200,
            CurseForgeFileId = 8323938,
            CurseForgeSlug = "all-the-mods-10",
            CurseForgeManifestName = "All the Mods 10",
            CurseForgeRequiredFileCount = 412,
            IconUrl = "https://example.com/pack.png"
        };

        var json = JsonSerializer.Serialize(instance, JsonOptions);
        var roundTripped = JsonSerializer.Deserialize<MinecraftInstance>(json, JsonOptions);

        Assert.NotNull(roundTripped);
        Assert.Equal(925200, roundTripped.CurseForgeProjectId);
        Assert.Equal(8323938, roundTripped.CurseForgeFileId);
        Assert.Equal("all-the-mods-10", roundTripped.CurseForgeSlug);
        Assert.Equal("All the Mods 10", roundTripped.CurseForgeManifestName);
        Assert.Equal(412, roundTripped.CurseForgeRequiredFileCount);
        Assert.Equal("https://example.com/pack.png", roundTripped.IconUrl);
    }
}
