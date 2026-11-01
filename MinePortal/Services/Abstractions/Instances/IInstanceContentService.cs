namespace MinePortal.Services.Abstractions.Instances;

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
