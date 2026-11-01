namespace MinePortal.Models.Content;

public sealed record PackUpdatePreview(
    string InstanceName,
    string TargetLabel,
    string? ChangelogHtml);
