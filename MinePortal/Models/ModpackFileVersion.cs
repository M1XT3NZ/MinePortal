namespace MinePortal.Models;

public sealed record ModpackFileVersion(
    int FileId,
    string DisplayName,
    string FileName,
    DateTimeOffset ReleaseDate,
    string MinecraftVersionLabel,
    IReadOnlyList<string> GameVersions)
{
    public string SummaryLabel => string.IsNullOrWhiteSpace(MinecraftVersionLabel)
        ? DisplayName
        : $"{DisplayName} · {MinecraftVersionLabel}";
}
