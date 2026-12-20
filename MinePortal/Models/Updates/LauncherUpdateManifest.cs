namespace MinePortal.Models.Updates;

public sealed class LauncherUpdateManifest
{
    public string Version { get; set; } = string.Empty;

    public string DownloadUrl { get; set; } = string.Empty;

    public string ReleaseNotes { get; set; } = string.Empty;

    public string? Sha256 { get; set; }

    /// <summary>Setup.exe for installs the zip can't be unpacked over (Program Files).</summary>
    public string? InstallerUrl { get; set; }

    public string? InstallerSha256 { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
}

public sealed record LauncherUpdateCheckResult(
    bool UpdateAvailable,
    string CurrentVersion,
    string? AvailableVersion,
    string? DownloadUrl,
    string? ReleaseNotes,
    string Message,
    string? Sha256 = null,
    string? InstallerUrl = null,
    string? InstallerSha256 = null);
