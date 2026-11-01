namespace MinePortal.Services.Abstractions.Instances;

public interface IInstanceScreenshotService
{
    Task<IReadOnlyList<InstanceScreenshot>> GetScreenshotsAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task<Avalonia.Media.Imaging.Bitmap?> GetThumbnailAsync(
        InstanceScreenshot screenshot,
        CancellationToken cancellationToken = default);

    Task RevealAsync(InstanceScreenshot screenshot, CancellationToken cancellationToken = default);

    Task OpenScreenshotsFolderAsync(MinecraftInstance instance, CancellationToken cancellationToken = default);
}
