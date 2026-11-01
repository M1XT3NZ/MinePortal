namespace MinePortal.Services.Abstractions.Content;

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
