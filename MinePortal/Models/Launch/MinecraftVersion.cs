namespace MinePortal.Models.Launch;

public enum MinecraftReleaseType
{
    Release,
    Snapshot,
    OldBeta,
    OldAlpha
}

public sealed record MinecraftVersion(
    string Id,
    MinecraftReleaseType Type,
    DateTimeOffset ReleaseTime,
    bool IsInstalled,
    bool IsLatest);
