namespace MinePortal.Services.Abstractions.Java;

public interface IJavaCompatibilityService
{
    Task<JavaCompatibilityResult> CheckAsync(
        MinecraftInstance instance,
        LauncherSettings settings,
        CancellationToken cancellationToken = default);
}
