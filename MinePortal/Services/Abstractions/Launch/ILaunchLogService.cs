namespace MinePortal.Services.Abstractions.Launch;

public interface ILaunchLogService
{
    Task<LaunchLogInfo?> GetLatestLogAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task<string> ReadLastLinesAsync(MinecraftInstance instance, int lineCount, CancellationToken cancellationToken = default);

    Task<string> ReadLikelyErrorAsync(MinecraftInstance instance, int fallbackLineCount, CancellationToken cancellationToken = default);

    Task OpenLatestLogAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);

    Task CopyTextAsync(string text, CancellationToken cancellationToken = default);
}
