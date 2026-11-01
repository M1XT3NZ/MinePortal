namespace MinePortal.Services.Abstractions.Content;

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
