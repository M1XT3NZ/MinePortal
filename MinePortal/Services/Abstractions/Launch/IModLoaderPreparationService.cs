namespace MinePortal.Services.Abstractions.Launch;

public interface IModLoaderPreparationService
{
    Task PrepareModLoaderAsync(MinecraftInstance instance, LauncherSettings settings, CancellationToken cancellationToken = default);
}
