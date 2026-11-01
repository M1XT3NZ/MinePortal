namespace MinePortal.Services.Abstractions.Launch;

public interface ILauncherService
{
    event EventHandler<LaunchProcessResult>? LaunchProcessExited;

    Task LaunchAsync(MinecraftInstance instance, LauncherSettings settings, CancellationToken cancellationToken = default);
}
