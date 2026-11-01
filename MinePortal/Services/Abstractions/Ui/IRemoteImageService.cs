using Avalonia.Media;

namespace MinePortal.Services.Abstractions.Ui;

public interface IRemoteImageService
{
    Task<IImage?> LoadAsync(string? imageUrl, CancellationToken cancellationToken = default);

    Task<IImage?> LoadAsync(
        string? imageUrl,
        string? localPath,
        CancellationToken cancellationToken = default);
}
