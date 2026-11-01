namespace MinePortal.Services.Abstractions.Instances;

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
