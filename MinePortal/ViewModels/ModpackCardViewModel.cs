using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpackCardViewModel(
    Modpack modpack,
    IRemoteImageService remoteImageService) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasArtwork))]
    private IImage? _artwork;

    public Modpack Modpack { get; } = modpack;

    public string Name => Modpack.Name;

    public string AuthorLabel => $"by {Modpack.Author}";

    public string Summary => Modpack.Summary;

    public string MinecraftVersion => Modpack.MinecraftVersion;

    public string Category => Modpack.Category;

    public string DownloadCountLabel => FormatDownloadCount(Modpack.DownloadCount);

    public string ResultMetaLabel => $"{Category} · MC {MinecraftVersion} · {DownloadCountLabel}";

    public string MinecraftVersionLabel => $"Minecraft {MinecraftVersion}";

    public bool HasArtwork => Artwork is not null;

    public string Initials
    {
        get
        {
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
            {
                return "?";
            }

            if (parts.Length == 1)
            {
                return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
            }

            return string.Concat(parts[0].AsSpan(0, 1), parts[1].AsSpan(0, 1)).ToUpperInvariant();
        }
    }

    public async Task LoadArtworkAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Artwork = await remoteImageService.LoadAsync(Modpack.IconUrl, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Artwork is optional; retain the initials fallback when loading is cancelled.
        }
        catch (Exception)
        {
            // Artwork failures must not affect browsing or installing a modpack.
        }
    }

    private static string FormatDownloadCount(long downloadCount)
    {
        return downloadCount switch
        {
            >= 1_000_000_000 => $"{downloadCount / 1_000_000_000d:0.#}B downloads",
            >= 1_000_000 => $"{downloadCount / 1_000_000d:0.#}M downloads",
            >= 1_000 => $"{downloadCount / 1_000d:0.#}K downloads",
            _ => $"{downloadCount:N0} downloads"
        };
    }
}
