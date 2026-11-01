namespace MinePortal.Models;

public sealed record ModpackInstallOptions(
    int CurseForgeFileId,
    MinecraftInstanceConfiguration Configuration)
{
    public string ModrinthVersionId { get; init; } = string.Empty;
}
