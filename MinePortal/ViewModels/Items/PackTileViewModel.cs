using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Items;

public sealed partial class PackTileViewModel : ObservableObject
{
    private readonly IRemoteImageService _remoteImageService;
    private readonly Func<PackTileViewModel, Task> _playAsync;
    private readonly Func<PackTileViewModel, Task> _openFolderAsync;
    private readonly Func<PackTileViewModel, Task> _openSettingsAsync;
    private readonly Func<PackTileViewModel, Task>? _checkUpdatesAsync;
    private readonly Func<PackTileViewModel, Task>? _installUpdateAsync;
    private readonly Func<PackTileViewModel, Task>? _repairAsync;
    private readonly Func<PackTileViewModel, Task>? _deleteAsync;
    private readonly Func<PackTileViewModel, Task>? _togglePinAsync;
    private readonly Action<PackTileViewModel> _select;
    private readonly Action<PackTileViewModel>? _openDetails;

    public PackTileViewModel(
        MinecraftInstance instance,
        IRemoteImageService remoteImageService,
        Func<PackTileViewModel, Task> playAsync,
        Func<PackTileViewModel, Task> openFolderAsync,
        Func<PackTileViewModel, Task> openSettingsAsync,
        Func<PackTileViewModel, Task>? checkUpdatesAsync = null,
        Func<PackTileViewModel, Task>? installUpdateAsync = null,
        Func<PackTileViewModel, Task>? repairAsync = null,
        Func<PackTileViewModel, Task>? deleteAsync = null,
        Action<PackTileViewModel>? select = null,
        Action<PackTileViewModel>? openDetails = null,
        Func<PackTileViewModel, Task>? togglePinAsync = null,
        bool isPinned = false)
    {
        Instance = instance;
        _remoteImageService = remoteImageService;
        _playAsync = playAsync;
        _openFolderAsync = openFolderAsync;
        _openSettingsAsync = openSettingsAsync;
        _checkUpdatesAsync = checkUpdatesAsync;
        _installUpdateAsync = installUpdateAsync;
        _repairAsync = repairAsync;
        _deleteAsync = deleteAsync;
        _togglePinAsync = togglePinAsync;
        _select = select ?? (_ => { });
        _openDetails = openDetails;
        IsPinned = isPinned;
    }

    public MinecraftInstance Instance { get; }

    public string Name => Instance.Name;

    public string MinecraftVersion => Instance.MinecraftVersion;

    public string LoaderLabel => string.IsNullOrWhiteSpace(Instance.ModLoaderVersion)
        ? Instance.Type.ToString()
        : $"{Instance.Type} {Instance.ModLoaderVersion}";

    public bool HasLastPlayed => Instance.LastPlayed is not null;

    public string LastPlayedLabel => Instance.LastPlayed is { } lastPlayed
        ? $"Last played {lastPlayed.LocalDateTime:g}"
        : string.Empty;

    public bool HasPlayTime => Instance.TotalPlayTimeSeconds > 0;

    public string PlayTimeLabel => HasPlayTime
        ? PlayTimeFormatter.Format(Instance.TotalPlayTimeSeconds)
        : string.Empty;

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

    public bool IsReady => Instance.IsInstalled;

    public bool HasUpdate => Instance.HasUpdate;

    public bool IsCurseForge => Instance.Type == InstanceType.CurseForge;

    public bool IsManagedModpack =>
        Instance.Type is InstanceType.CurseForge or InstanceType.Modrinth;

    public bool CanCheckUpdates => IsManagedModpack && _checkUpdatesAsync is not null;

    public bool CanInstallUpdate => IsManagedModpack && Instance.HasUpdate && _installUpdateAsync is not null;

    public bool CanRepair => IsManagedModpack && _repairAsync is not null;

    public bool CanDelete => _deleteAsync is not null;

    public bool CanTogglePin => _togglePinAsync is not null;

    public bool HasArtwork => Artwork is not null;

    public string SizeLabel => Instance.SizeBytes > 0
        ? FormatSize(Instance.SizeBytes)
        : string.Empty;

    public bool HasSizeLabel => !string.IsNullOrWhiteSpace(SizeLabel);

    public string PinMenuLabel => IsPinned ? "Unpin from top" : "Pin to top";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasArtwork))]
    private IImage? _artwork;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PinMenuLabel))]
    private bool _isPinned;

    private static string FormatSize(long bytes)
    {
        const double kb = 1024;
        const double mb = kb * 1024;
        const double gb = mb * 1024;
        return bytes >= gb ? $"{bytes / gb:0.#} GB"
            : bytes >= mb ? $"{bytes / mb:0.#} MB"
            : bytes >= kb ? $"{bytes / kb:0.#} KB"
            : $"{bytes} B";
    }

    public async Task LoadArtworkAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Artwork = await _remoteImageService.LoadAsync(Instance.IconUrl, Instance.IconPath, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Artwork is optional; keep initials fallback.
        }
        catch (Exception)
        {
            // Artwork failures must not block launching.
        }
    }

    [RelayCommand]
    private void Select() => _select(this);

    [RelayCommand]
    private void OpenDetails()
    {
        _select(this);
        _openDetails?.Invoke(this);
    }

    [RelayCommand]
    private Task PlayAsync() => _playAsync(this);

    [RelayCommand]
    private Task OpenFolderAsync() => _openFolderAsync(this);

    [RelayCommand]
    private Task OpenSettingsAsync() => _openSettingsAsync(this);

    [RelayCommand(CanExecute = nameof(CanCheckUpdates))]
    private Task CheckUpdatesAsync() => _checkUpdatesAsync?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private Task InstallUpdateAsync() => _installUpdateAsync?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanRepair))]
    private Task RepairAsync() => _repairAsync?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private Task DeleteAsync() => _deleteAsync?.Invoke(this) ?? Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanTogglePin))]
    private Task TogglePinAsync() => _togglePinAsync?.Invoke(this) ?? Task.CompletedTask;
}
