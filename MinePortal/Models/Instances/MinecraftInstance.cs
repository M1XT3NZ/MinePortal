namespace MinePortal.Models.Instances;

public enum InstanceType
{
    Vanilla,
    CurseForge,
    Modrinth,
    Fabric,
    Forge,
    NeoForge,
    Quilt
}

public sealed record MinecraftInstance(
    string Id,
    string Name,
    InstanceType Type,
    string MinecraftVersion,
    string? ModLoaderVersion,
    string? IconPath,
    DateTimeOffset? LastPlayed,
    long SizeBytes,
    bool IsInstalled,
    bool HasUpdate)
{
    public string GameDirectory { get; init; } = string.Empty;

    public int MinimumRamMb { get; init; } = 2048;

    public int MaximumRamMb { get; init; } = 6144;

    public string JavaExecutablePath { get; init; } = string.Empty;

    public string JvmArguments { get; init; } = string.Empty;

    public int ScreenWidth { get; init; } = 1280;

    public int ScreenHeight { get; init; } = 720;

    public int CurseForgeProjectId { get; init; }

    public int CurseForgeFileId { get; init; }

    public string CurseForgeSlug { get; init; } = string.Empty;

    public string CurseForgeManifestName { get; init; } = string.Empty;

    public int CurseForgeRequiredFileCount { get; init; }

    public string ModrinthProjectId { get; init; } = string.Empty;

    public string ModrinthVersionId { get; init; } = string.Empty;

    public string ModrinthSlug { get; init; } = string.Empty;

    /// <summary>Remote artwork URL from CurseForge/Modrinth. Prefer IconPath when present.</summary>
    public string? IconUrl { get; init; }

    /// <summary>Accumulated play time across completed Minecraft sessions.</summary>
    public long TotalPlayTimeSeconds { get; init; }
}
