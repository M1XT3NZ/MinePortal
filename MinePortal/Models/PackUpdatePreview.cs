namespace MinePortal.Models;

public sealed record PackUpdatePreview(
    string InstanceName,
    string TargetLabel,
    string? ChangelogHtml);
