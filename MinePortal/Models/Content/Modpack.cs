namespace MinePortal.Models.Content;

public sealed record Modpack(
    string Id,
    string Name,
    string Author,
    string Summary,
    string MinecraftVersion,
    string Category,
    string ModUrl,
    long DownloadCount,
    bool IsInstalled,
    bool HasUpdate)
{
    public int CurseForgeProjectId { get; init; }

    public int CurseForgeFileId { get; init; }

    public string ModrinthProjectId { get; init; } = string.Empty;

    public string ModrinthVersionId { get; init; } = string.Empty;

    public string Provider { get; init; } = "CurseForge";

    public string Slug { get; init; } = string.Empty;

    public string? IconUrl { get; init; }
}
