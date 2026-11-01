namespace MinePortal.Models.Content;

public sealed class ContentUpdateInfo
{
    public string Id { get; init; } = string.Empty;

    public string Provider { get; init; } = string.Empty;

    public string ProjectId { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string FileName { get; init; } = string.Empty;

    public string CurrentFileId { get; init; } = string.Empty;

    public string LatestFileId { get; init; } = string.Empty;

    public string LatestDisplayName { get; init; } = string.Empty;

    public bool HasUpdate { get; init; }

    public InstanceContentCategory Category { get; init; } = InstanceContentCategory.Mods;
}
