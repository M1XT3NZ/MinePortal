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
    Task<IReadOnlyList<Modpack>> SearchModpacksAsync(string query, string? category, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentMod>> SearchModsAsync(
        string query,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ContentModFile>> GetModFilesAsync(
        int projectId,
        string? minecraftVersion,
        CancellationToken cancellationToken = default);

    Task InstallModAsync(
        MinecraftInstance instance,
        ContentMod mod,
        ContentModFile file,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackAsync(
        Modpack modpack,
        ModpackInstallOptions options,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModpackFileVersion>> GetModpackFilesAsync(
        int projectId,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CheckForUpdatesAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallUpdateAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackFileAsync(
        MinecraftInstance instance,
        int fileId,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> RepairInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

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

    Task<MinecraftInstance> ImportAsync(string archivePath, CancellationToken cancellationToken = default);
}

public interface IInstanceContentService
{
    Task<InstanceContentSnapshot> GetSnapshotAsync(
        MinecraftInstance instance,
        bool includeSizes = true,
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
}

public interface IModpackInstallDialogService
{
    Task<ModpackInstallOptions?> ShowAsync(
        Modpack modpack,
        IReadOnlyList<ModpackFileVersion> versions,
        LauncherSettings settings,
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
}

public interface IInstanceService
{
    Task<IReadOnlyList<MinecraftInstance>> GetInstancesAsync(CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateVanillaInstanceAsync(string name, string version, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> CreateVanillaInstanceAsync(MinecraftInstanceConfiguration configuration, CancellationToken cancellationToken = default);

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

    Task<MinecraftInstance> UpdateCurseForgeMetadataAsync(
        string instanceId,
        int curseForgeFileId,
        string curseForgeManifestName,
        int curseForgeRequiredFileCount,
        string? minecraftVersion,
        string? modLoaderVersion,
        bool hasUpdate,
        CancellationToken cancellationToken = default);

    Task DeleteInstanceAsync(string instanceId, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> DuplicateInstanceAsync(string instanceId, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> RegisterImportedInstanceAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);
}

public interface IModrinthService
{
    Task<IReadOnlyList<Modpack>> SearchModpacksAsync(string query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModpackFileVersion>> GetModpackVersionsAsync(
        string projectId,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> InstallModpackAsync(
        Modpack modpack,
        ModpackInstallOptions options,
        CancellationToken cancellationToken = default);
}

public interface ISettingsService
{
    Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default);
}
