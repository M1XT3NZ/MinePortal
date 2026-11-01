namespace MinePortal.Models.Content;

public sealed record ModpackInstallOptions(
    int CurseForgeFileId,
    MinecraftInstanceConfiguration Configuration)
{
    public string ModrinthVersionId { get; init; } = string.Empty;
}
