namespace MinePortal.Models;

public sealed class LauncherSettings
{
    public int SchemaVersion { get; set; } = 1;

    public string ActiveAccountId { get; set; } = string.Empty;

    public int MinimumRamMb { get; set; } = 2048;

    public int MaximumRamMb { get; set; } = 6144;

    public string JavaExecutablePath { get; set; } = string.Empty;

    public string MinecraftDirectory { get; set; } = string.Empty;

    public string Theme { get; set; } = "Dark";

    public string Language { get; set; } = "English";

    public bool EnableAutomaticUpdates { get; set; } = true;

    public string UpdateManifestUrl { get; set; } = Helpers.Constants.DefaultUpdateManifestUrl;

    public bool CloseLauncherAfterGameStarts { get; set; }
}
