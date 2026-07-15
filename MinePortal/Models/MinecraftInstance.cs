namespace MinePortal.Models;

public enum InstanceType
{
    Vanilla,
    CurseForge,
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
}
