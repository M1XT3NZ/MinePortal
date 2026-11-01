namespace MinePortal.Services.Abstractions.Java;

public interface IJavaRuntimeInstaller
{
    Task InstallRecommendedRuntimeAsync(CancellationToken cancellationToken = default);

    Task InstallRuntimeForVersionAsync(string versionId, CancellationToken cancellationToken = default);
}
