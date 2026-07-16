using Avalonia.Media;

namespace MinePortal.Services;

public interface IRemoteImageService
{
    Task<IImage?> LoadAsync(string? imageUrl, CancellationToken cancellationToken = default);
}
