using MinePortal.Models;

namespace MinePortal.Services;

public interface IMinecraftService
{
    Task<IReadOnlyList<MinecraftVersion>> GetAvailableVersionsAsync(CancellationToken cancellationToken = default);

    Task DownloadVersionMetadataAsync(string versionId, CancellationToken cancellationToken = default);

    Task InstallVersionAsync(string versionId, CancellationToken cancellationToken = default);
}

public interface ICurseForgeService
{
    Task<IReadOnlyList<string>> GetModpackCategoriesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Modpack>> SearchModpacksAsync(
        string query,
        string? category,
        int offset = 0,
        int pageSize = 25,
        string? minecraftVersion = null,
        string? modLoader = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentMod>> SearchModsAsync(
        string query,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentMod>> SearchContentAsync(
        string query,
        int classId,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentModFile>> GetModFilesAsync(
        int projectId,
        string? minecraftVersion,
        CancellationToken cancellationToken = default);

    Task<ContentInstallResult> InstallModAsync(
        MinecraftInstance instance,
        ContentMod mod,
        ContentModFile file,
        InstanceContentCategory category = InstanceContentCategory.Mods,
        CancellationToken cancellationToken = default);

    Task<int> CountInstallDependenciesAsync(
        MinecraftInstance instance,
        ContentMod mod,
        ContentModFile file,
        InstanceContentCategory category = InstanceContentCategory.Mods,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackAsync(
        Modpack modpack,
        ModpackInstallOptions options,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModpackFileVersion>> GetModpackFilesAsync(
        int projectId,
        CancellationToken cancellationToken = default);

    Task<string?> GetProjectIconUrlAsync(int projectId, CancellationToken cancellationToken = default);

    Task<string?> GetProjectDescriptionHtmlAsync(int projectId, CancellationToken cancellationToken = default);

    Task<string?> GetFileChangelogHtmlAsync(int projectId, int fileId, CancellationToken cancellationToken = default);

    Task<PackUpdatePreview?> GetUpdatePreviewAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task<string?> GetProjectWebsiteUrlAsync(int projectId, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CheckForUpdatesAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallUpdateAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackFileAsync(
        MinecraftInstance instance,
        int fileId,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> RepairInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentUpdateInfo>> CheckContentUpdatesAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task InstallContentUpdatesAsync(
        MinecraftInstance instance,
        IReadOnlyList<string> selectedIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MinecraftModLoaderIndex>> GetMinecraftModLoadersAsync(
        string minecraftVersion,
        bool includeAll,
        CancellationToken cancellationToken = default);

    Task<MinecraftModLoader?> GetMinecraftModLoaderAsync(
        string modLoaderName,
        CancellationToken cancellationToken = default);
}

public interface IAuthenticationService
{
    event EventHandler<Account?>? CurrentAccountChanged;

    event EventHandler<string>? AuthenticationStatusChanged;

    /// <summary>Last known account for UI (may lack a live token until silent restore finishes).</summary>
    Account? CurrentAccount { get; }

    Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken cancellationToken = default);

    Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default);

    Task SetActiveAccountAsync(string accountId, CancellationToken cancellationToken = default);

    Task RemoveAccountAsync(string accountId, CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);
}

public interface ILauncherService
{
    event EventHandler<LaunchProcessResult>? LaunchProcessExited;

    Task LaunchAsync(MinecraftInstance instance, LauncherSettings settings, CancellationToken cancellationToken = default);
}

public interface IModLoaderPreparationService
{
    Task PrepareModLoaderAsync(MinecraftInstance instance, LauncherSettings settings, CancellationToken cancellationToken = default);
}

public interface IJavaService
{
    Task<IReadOnlyList<JavaInstallation>> FindInstallationsAsync(CancellationToken cancellationToken = default);

    Task<JavaInstallation?> ProbeInstallationAsync(string javaExecutablePath, CancellationToken cancellationToken = default);

    void InvalidateDiscoveryCache();
}

public interface IJavaCompatibilityService
{
    Task<JavaCompatibilityResult> CheckAsync(
        MinecraftInstance instance,
        LauncherSettings settings,
        CancellationToken cancellationToken = default);
}

public interface IJavaRuntimeInstaller
{
    Task InstallRecommendedRuntimeAsync(CancellationToken cancellationToken = default);

    Task InstallRuntimeForVersionAsync(string versionId, CancellationToken cancellationToken = default);
}

public interface IDownloadService
{
    event EventHandler? QueueChanged;

    event EventHandler? HistoryChanged;

    Task<IReadOnlyList<DownloadTask>> GetQueueAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DownloadHistoryEntry>> GetHistoryAsync(CancellationToken cancellationToken = default);

    Task ClearHistoryAsync(CancellationToken cancellationToken = default);

    Task CancelAsync(string taskId, CancellationToken cancellationToken = default);
}

public readonly record struct DownloadOperationHandle(string Id, CancellationToken CancellationToken);

public interface ILaunchLogService
{
    Task<LaunchLogInfo?> GetLatestLogAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<string> ReadLastLinesAsync(MinecraftInstance instance, int lineCount, CancellationToken cancellationToken = default);

    Task<string> ReadLikelyErrorAsync(MinecraftInstance instance, int fallbackLineCount, CancellationToken cancellationToken = default);

    Task OpenLatestLogAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task CopyTextAsync(string text, CancellationToken cancellationToken = default);
}

public interface ILauncherDownloadReporter
{
    DownloadOperationHandle StartOperation(
        string name,
        string logMessage,
        CancellationToken cancellationToken = default,
        bool persistToHistory = false);

    void ReportTaskProgress(string operationId, string name, int progressedTasks, int totalTasks, string logMessage);

    void ReportByteProgress(string operationId, long progressedBytes, long totalBytes);

    void CompleteOperation(string operationId, string logMessage);

    void FailOperation(string operationId, string logMessage);

    void CancelOperation(string operationId, string logMessage);
}

public interface IFilePickerService
{
    Task<string?> PickFolderAsync(
        string title,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<string?> PickExecutableAsync(
        string title,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<string?> PickOpenFileAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> PickOpenFilesAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<string?> PickSaveFileAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string suggestedFileName,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);
}

public sealed record FilePickerTypeFilter(string Name, IReadOnlyList<string> Patterns);

public interface IInstanceImportExportService
{
    Task ExportAsync(MinecraftInstance instance, string destinationPath, CancellationToken cancellationToken = default);

    Task ExportPlainGameDirectoryAsync(
        MinecraftInstance instance,
        string destinationPath,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> ImportAsync(string archivePath, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> ImportFromPrismFolderAsync(string folderPath, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MinecraftInstance>> ImportFromPrismInstancesRootAsync(
        string folderPath,
        CancellationToken cancellationToken = default);

    Task ExportToPrismFolderAsync(
        MinecraftInstance instance,
        string destinationFolder,
        CancellationToken cancellationToken = default);
}

public interface IInstanceContentService
{
    Task<InstanceContentSnapshot> GetSnapshotAsync(
        MinecraftInstance instance,
        bool includeSizes = true,
        CancellationToken cancellationToken = default);

    Task<InstanceContentSummary> GetSummaryAsync(
        MinecraftInstance instance,
        bool includeSize = true,
        CancellationToken cancellationToken = default);

    Task SetEnabledAsync(
        MinecraftInstance instance,
        InstanceContentItem item,
        bool enabled,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        MinecraftInstance instance,
        InstanceContentItem item,
        CancellationToken cancellationToken = default);

    Task RevealAsync(
        MinecraftInstance instance,
        InstanceContentItem item,
        CancellationToken cancellationToken = default);

    string GetGameDirectory(MinecraftInstance instance);

    string GetCategoryDirectory(MinecraftInstance instance, InstanceContentCategory category);

    Task<IReadOnlyList<string>> ImportFilesAsync(
        MinecraftInstance instance,
        InstanceContentCategory category,
        IReadOnlyList<string> sourcePaths,
        CancellationToken cancellationToken = default);
}

public interface IModpackInstallDialogService
{
    Task<ModpackInstallOptions?> ShowAsync(
        Modpack modpack,
        IReadOnlyList<ModpackFileVersion> versions,
        LauncherSettings settings,
        CancellationToken cancellationToken = default);

    Task ShowOverviewAsync(
        string packName,
        string? summary,
        string htmlDocument,
        string? websiteUrl,
        CancellationToken cancellationToken = default);
}

public interface IConfirmationDialogService
{
    Task<bool> ConfirmInstanceDeletionAsync(string instanceName, CancellationToken cancellationToken = default);

    Task<bool> ConfirmContentDeletionAsync(
        string itemName,
        string instanceName,
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmDiscardInstanceChangesAsync(
        string instanceName,
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmPackUpdateAsync(
        PackUpdatePreview preview,
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmActionAsync(
        string title,
        string heading,
        string message,
        string confirmLabel = "Continue",
        bool destructive = false,
        CancellationToken cancellationToken = default);
}

public interface IInstanceService
{
    Task<IReadOnlyList<MinecraftInstance>> GetInstancesAsync(CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateVanillaInstanceAsync(string name, string version, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateVanillaInstanceAsync(MinecraftInstanceConfiguration configuration, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateModLoaderInstanceAsync(
        MinecraftInstanceConfiguration configuration,
        InstanceType loaderType,
        string modLoaderVersion,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateCurseForgeInstanceAsync(
        MinecraftInstanceConfiguration configuration,
        string? modLoaderVersion,
        int curseForgeProjectId,
        int curseForgeFileId,
        string curseForgeSlug,
        string curseForgeManifestName,
        int curseForgeRequiredFileCount,
        string? iconUrl = null,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateModrinthInstanceAsync(
        MinecraftInstanceConfiguration configuration,
        string? modLoaderVersion,
        string modrinthProjectId,
        string modrinthVersionId,
        string modrinthSlug,
        string? iconUrl = null,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> UpdateInstanceAsync(string instanceId, MinecraftInstanceConfiguration configuration, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> SetInstanceUpdateStateAsync(string instanceId, bool hasUpdate, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> SetInstanceSizeAsync(string instanceId, long sizeBytes, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> UpdateCurseForgeMetadataAsync(
        string instanceId,
        int curseForgeFileId,
        string curseForgeManifestName,
        int curseForgeRequiredFileCount,
        string? minecraftVersion,
        string? modLoaderVersion,
        bool hasUpdate,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> UpdateModrinthMetadataAsync(
        string instanceId,
        string modrinthVersionId,
        string? minecraftVersion,
        string? modLoaderVersion,
        bool hasUpdate,
        CancellationToken cancellationToken = default);

    Task DeleteInstanceAsync(string instanceId, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> DuplicateInstanceAsync(string instanceId, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> RegisterImportedInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> SetInstanceIconUrlAsync(
        string instanceId,
        string? iconUrl,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> SetInstanceIconAsync(
        string instanceId,
        string? iconUrl,
        string? iconPath,
        CancellationToken cancellationToken = default);
}

public interface IInstanceIconCacheService
{
    /// <summary>Downloads <paramref name="iconUrl"/> into the local icons cache and returns the file path.</summary>
    Task<string?> EnsureCachedAsync(
        string instanceId,
        string? iconUrl,
        CancellationToken cancellationToken = default);
}

public interface IModrinthService
{
    Task<IReadOnlyList<string>> GetModpackCategoriesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Modpack>> SearchModpacksAsync(
        string query,
        string? category = null,
        int offset = 0,
        int pageSize = 25,
        string? minecraftVersion = null,
        string? modLoader = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentMod>> SearchModsAsync(
        string query,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentMod>> SearchContentAsync(
        string query,
        string projectType,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentModFile>> GetModVersionsAsync(
        string projectId,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default);

    Task InstallModAsync(
        MinecraftInstance instance,
        ContentMod mod,
        ContentModFile file,
        InstanceContentCategory category = InstanceContentCategory.Mods,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModpackFileVersion>> GetModpackVersionsAsync(
        string projectId,
        CancellationToken cancellationToken = default);

    Task<string?> GetProjectIconUrlAsync(string projectId, CancellationToken cancellationToken = default);

    Task<string?> GetProjectDescriptionHtmlAsync(string projectId, CancellationToken cancellationToken = default);

    Task<string?> GetVersionChangelogHtmlAsync(string versionId, CancellationToken cancellationToken = default);

    Task<PackUpdatePreview?> GetUpdatePreviewAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task<string?> GetProjectWebsiteUrlAsync(string projectId, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackAsync(
        Modpack modpack,
        ModpackInstallOptions options,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CheckForUpdatesAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallUpdateAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackVersionAsync(
        MinecraftInstance instance,
        string modrinthVersionId,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> RepairInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentUpdateInfo>> CheckContentUpdatesAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task InstallContentUpdatesAsync(
        MinecraftInstance instance,
        IReadOnlyList<string> selectedIds,
        CancellationToken cancellationToken = default);
}

public interface ISettingsService
{
    Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default);
}

public interface ILauncherUpdateService
{
    event EventHandler? ShutdownRequested;

    Task<LauncherUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);

    Task OpenDownloadPageAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default);

    Task DownloadUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default);

    Task ApplyUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default);

    string? ResolveExistingPackagePath(string version);
}

public interface IInstanceScreenshotService
{
    Task<IReadOnlyList<InstanceScreenshot>> GetScreenshotsAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task<Avalonia.Media.Imaging.Bitmap?> GetThumbnailAsync(
        InstanceScreenshot screenshot,
        CancellationToken cancellationToken = default);

    Task RevealAsync(InstanceScreenshot screenshot, CancellationToken cancellationToken = default);

    Task OpenScreenshotsFolderAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);
}

public interface IInstanceServerListService
{
    Task<IReadOnlyList<InstanceServerEntry>> GetServersAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task SaveServersAsync(
        MinecraftInstance instance,
        IReadOnlyList<InstanceServerEntry> servers,
        CancellationToken cancellationToken = default);
}

public interface IPluginHost
{
    IServiceProvider Services { get; }

    void Log(string message);
}

public interface IMinePortalPlugin
{
    string Id { get; }

    string Name { get; }

    string Version { get; }

    Task InitializeAsync(IPluginHost host, CancellationToken cancellationToken = default);
}

public interface IPluginService
{
    IReadOnlyList<LoadedPluginInfo> LoadedPlugins { get; }

    IReadOnlyList<string> Logs { get; }

    Task LoadPluginsAsync(CancellationToken cancellationToken = default);

    Task UnloadPluginsAsync(CancellationToken cancellationToken = default);

    Task SetPluginEnabledAsync(string pluginId, bool enabled, CancellationToken cancellationToken = default);

    string PluginsDirectory { get; }
}
