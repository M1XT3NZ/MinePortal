using MinePortal.Helpers;

namespace MinePortal.Services.Settings;

public sealed class SettingsService(
    IJsonFileStore jsonFileStore,
    IAppDataPaths appDataPaths) : ISettingsService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LauncherSettings? _cached;

    public async Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cached is not null)
            {
                return Clone(_cached);
            }

            var settings = await jsonFileStore.ReadAsync(
                appDataPaths.SettingsFilePath,
                CreateDefaultSettings,
                cancellationToken);

            _cached = Normalize(settings);
            return Clone(_cached);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var normalized = Normalize(settings);
            await jsonFileStore.WriteAsync(
                appDataPaths.SettingsFilePath,
                normalized,
                cancellationToken);
            _cached = Clone(normalized);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static LauncherSettings Clone(LauncherSettings settings) =>
        new()
        {
            SchemaVersion = settings.SchemaVersion,
            ActiveAccountId = settings.ActiveAccountId,
            MinimumRamMb = settings.MinimumRamMb,
            MaximumRamMb = settings.MaximumRamMb,
            JavaExecutablePath = settings.JavaExecutablePath,
            MinecraftDirectory = settings.MinecraftDirectory,
            Theme = settings.Theme,
            Language = settings.Language,
            EnableAutomaticUpdates = settings.EnableAutomaticUpdates,
            AutoApplyUpdates = settings.AutoApplyUpdates,
            UpdateManifestUrl = settings.UpdateManifestUrl,
            CloseLauncherAfterGameStarts = settings.CloseLauncherAfterGameStarts,
            MinimizeLauncherWhilePlaying = settings.MinimizeLauncherWhilePlaying,
            OpenFolderAfterCreate = settings.OpenFolderAfterCreate,
            DefaultJvmArguments = settings.DefaultJvmArguments,
            DefaultScreenWidth = settings.DefaultScreenWidth,
            DefaultScreenHeight = settings.DefaultScreenHeight,
            ShowSnapshotVersions = settings.ShowSnapshotVersions,
            ShowHistoricalVersions = settings.ShowHistoricalVersions,
            DiscoverProvider = settings.DiscoverProvider,
            DiscoverSearchQuery = settings.DiscoverSearchQuery,
            DiscoverCategory = settings.DiscoverCategory,
            DiscoverMinecraftVersion = settings.DiscoverMinecraftVersion,
            DiscoverModLoader = settings.DiscoverModLoader,
            PackUpdateChannel = settings.PackUpdateChannel,
            PinnedInstanceIds = [..settings.PinnedInstanceIds ?? []],
            InstanceSortOrder = [..settings.InstanceSortOrder ?? []],
            HomeSortMode = settings.HomeSortMode
        };

    private LauncherSettings CreateDefaultSettings() =>
        new()
        {
            SchemaVersion = 1,
            MinecraftDirectory = appDataPaths.MinecraftDirectory,
            Theme = "Dark",
            Language = "English"
        };

    private LauncherSettings Normalize(LauncherSettings settings)
    {
        settings.SchemaVersion = 1;

        if (settings.MinimumRamMb < 512)
        {
            settings.MinimumRamMb = 2048;
        }

        if (settings.MaximumRamMb < settings.MinimumRamMb)
        {
            settings.MaximumRamMb = Math.Max(settings.MinimumRamMb, 4096);
        }

        if (string.IsNullOrWhiteSpace(settings.MinecraftDirectory))
        {
            settings.MinecraftDirectory = appDataPaths.MinecraftDirectory;
        }

        if (string.IsNullOrWhiteSpace(settings.Theme))
        {
            settings.Theme = "Dark";
        }

        settings.Language = LocalizationLoader.Normalize(settings.Language);
        settings.DefaultJvmArguments ??= string.Empty;
        settings.UpdateManifestUrl = string.IsNullOrWhiteSpace(settings.UpdateManifestUrl)
                                     || settings.UpdateManifestUrl.Trim().Equals(
                                         Constants.LegacyUpdateManifestUrl,
                                         StringComparison.OrdinalIgnoreCase)
            ? Constants.DefaultUpdateManifestUrl
            : settings.UpdateManifestUrl.Trim();

        if (settings.DefaultScreenWidth < 854)
        {
            settings.DefaultScreenWidth = 1280;
        }

        if (settings.DefaultScreenHeight < 480)
        {
            settings.DefaultScreenHeight = 720;
        }

        settings.PinnedInstanceIds ??= [];
        settings.InstanceSortOrder ??= [];
        if (string.IsNullOrWhiteSpace(settings.HomeSortMode))
        {
            settings.HomeSortMode = "LastPlayed";
        }

        return settings;
    }
}
