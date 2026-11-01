namespace MinePortal.Models.Content;

public sealed record ContentMod(
    string Id,
    string Name,
    string Author,
    string Summary,
    string Provider,
    long DownloadCount,
    string? IconUrl)
{
    public int CurseForgeProjectId { get; init; }

    public string ModrinthProjectId { get; init; } = string.Empty;

    public string Slug { get; init; } = string.Empty;
}

public sealed record ContentModFile(
    string Id,
    string DisplayName,
    string FileName,
    string DownloadUrl,
    DateTimeOffset ReleaseDate,
    string MinecraftVersionLabel);
