namespace MinePortal.Services.Abstractions.Settings;

public interface ILauncherUpdateService
{
    event EventHandler? ShutdownRequested;

    Task<LauncherUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);

    Task OpenDownloadPageAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default);

    Task DownloadUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default);

    Task ApplyUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default);

    string? ResolveExistingPackagePath(string version);
}
