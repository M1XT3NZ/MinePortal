namespace MinePortal.Models;

public sealed record ModpackInstallOptions(
    int CurseForgeFileId,
    MinecraftInstanceConfiguration Configuration);
