namespace MinePortal.Models.Content;

public sealed record ModpackFileVersion(
    int FileId,
    string DisplayName,
    string FileName,
    DateTimeOffset ReleaseDate,
    string MinecraftVersionLabel,
    IReadOnlyList<string> GameVersions)
{
    public string ModrinthVersionId { get; init; } = string.Empty;

    public string SummaryLabel => string.IsNullOrWhiteSpace(MinecraftVersionLabel)
        ? DisplayName
        : $"{DisplayName} · {MinecraftVersionLabel}";
}
