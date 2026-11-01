using CommunityToolkit.Mvvm.ComponentModel;
using MinePortal.Models.Content;

namespace MinePortal.Models.Settings;

public sealed partial class LauncherSettings : ObservableObject
{
    public int SchemaVersion { get; set; } = 1;

    public string ActiveAccountId { get; set; } = string.Empty;

    [ObservableProperty]
    private int _minimumRamMb = 2048;

    [ObservableProperty]
    private int _maximumRamMb = 6144;

    [ObservableProperty]
    private string _javaExecutablePath = string.Empty;

    [ObservableProperty]
    private string _minecraftDirectory = string.Empty;

    [ObservableProperty]
    private string _theme = "Dark";

    [ObservableProperty]
    private string _language = "English";

    [ObservableProperty]
    private bool _enableAutomaticUpdates = true;

    [ObservableProperty]
    private bool _autoApplyUpdates;

    [ObservableProperty]
    private string _updateManifestUrl = Helpers.Constants.DefaultUpdateManifestUrl;

    [ObservableProperty]
    private bool _closeLauncherAfterGameStarts;

    [ObservableProperty]
    private bool _minimizeLauncherWhilePlaying;

    [ObservableProperty]
    private bool _openFolderAfterCreate;

    [ObservableProperty]
    private string _defaultJvmArguments = string.Empty;

    [ObservableProperty]
    private int _defaultScreenWidth = 1280;

    [ObservableProperty]
    private int _defaultScreenHeight = 720;

    [ObservableProperty]
    private bool _showSnapshotVersions;

    [ObservableProperty]
    private bool _showHistoricalVersions;

    public string DiscoverProvider { get; set; } = "CurseForge";

    public string DiscoverSearchQuery { get; set; } = string.Empty;

    public string DiscoverCategory { get; set; } = "All";

    public string DiscoverMinecraftVersion { get; set; } = "Any";

    public string DiscoverModLoader { get; set; } = "Any";

    /// <summary>Preferred channel when checking pack and managed content updates.</summary>
    [ObservableProperty]
    private PackUpdateChannel _packUpdateChannel = PackUpdateChannel.Release;

    public List<string> PinnedInstanceIds { get; set; } = [];

    /// <summary>Optional custom Home order (instance ids). Empty means last-played default.</summary>
    public List<string> InstanceSortOrder { get; set; } = [];

    /// <summary>Home sort mode: LastPlayed, Name, or PinnedFirst.</summary>
    public string HomeSortMode { get; set; } = "LastPlayed";
}
