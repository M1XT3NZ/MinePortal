namespace MinePortal.Services.Abstractions.Java;

public interface IJavaService
{
    Task<IReadOnlyList<JavaInstallation>> FindInstallationsAsync(CancellationToken cancellationToken = default);

    Task<JavaInstallation?> ProbeInstallationAsync(string javaExecutablePath, CancellationToken cancellationToken = default);

    void InvalidateDiscoveryCache();
}
