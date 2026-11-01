namespace MinePortal.Tests.Services.Launch;

public sealed class CmlibMinecraftLauncherServiceTests
{
    [Theory]
    [InlineData("release", MinecraftReleaseType.Release)]
    [InlineData("RELEASE", MinecraftReleaseType.Release)]
    [InlineData("snapshot", MinecraftReleaseType.Snapshot)]
    [InlineData("old_beta", MinecraftReleaseType.OldBeta)]
    [InlineData("old-alpha", MinecraftReleaseType.OldAlpha)]
    [InlineData("old_alpha", MinecraftReleaseType.OldAlpha)]
    [InlineData("unknown", MinecraftReleaseType.Release)]
    [InlineData(null, MinecraftReleaseType.Release)]
    public void MapReleaseType_MapsKnownManifestValues(string? manifestType, MinecraftReleaseType expected) =>
        Assert.Equal(expected, CmlibMinecraftLauncherService.MapReleaseType(manifestType));

    [Theory]
    [InlineData(MinecraftReleaseType.Release, false, false, true)]
    [InlineData(MinecraftReleaseType.Snapshot, false, false, false)]
    [InlineData(MinecraftReleaseType.Snapshot, true, false, true)]
    [InlineData(MinecraftReleaseType.OldBeta, false, false, false)]
    [InlineData(MinecraftReleaseType.OldAlpha, false, false, false)]
    [InlineData(MinecraftReleaseType.OldBeta, false, true, true)]
    public void ShouldShowVersion_RespectsSnapshotAndHistoricalSettings(
        MinecraftReleaseType type,
        bool showSnapshots,
        bool showHistorical,
        bool expectedVisible)
    {
        var version = new MinecraftVersion("test", type, DateTimeOffset.UtcNow, false, false);
        var settings = new LauncherSettings
        {
            ShowSnapshotVersions = showSnapshots,
            ShowHistoricalVersions = showHistorical
        };

        Assert.Equal(expectedVisible, CmlibMinecraftLauncherService.ShouldShowVersion(version, settings));
    }
}
