namespace MinePortal.Services.Abstractions.Launch;

public interface IMinecraftService
{
    Task<IReadOnlyList<MinecraftVersion>> GetAvailableVersionsAsync(CancellationToken cancellationToken = default);

    Task DownloadVersionMetadataAsync(string versionId, CancellationToken cancellationToken = default);

    Task InstallVersionAsync(string versionId, CancellationToken cancellationToken = default);
}
