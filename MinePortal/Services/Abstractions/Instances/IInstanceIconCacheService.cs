namespace MinePortal.Services.Abstractions.Instances;

public interface IInstanceIconCacheService
{
    /// <summary>Downloads <paramref name="iconUrl"/> into the local icons cache and returns the file path.</summary>
    Task<string?> EnsureCachedAsync(
        string instanceId,
        string? iconUrl,
        CancellationToken cancellationToken = default);
}
