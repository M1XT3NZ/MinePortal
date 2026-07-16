using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;

namespace MinePortal.ViewModels;

public sealed partial class PackTileViewModel : ObservableObject
{
    private readonly Func<PackTileViewModel, Task> _playAsync;
    private readonly Func<PackTileViewModel, Task> _openFolderAsync;
    private readonly Func<PackTileViewModel, Task> _openSettingsAsync;
    private readonly Func<PackTileViewModel, Task>? _repairAsync;

    public PackTileViewModel(
        MinecraftInstance instance,
        Func<PackTileViewModel, Task> playAsync,
        Func<PackTileViewModel, Task> openFolderAsync,
        Func<PackTileViewModel, Task> openSettingsAsync,
        Func<PackTileViewModel, Task>? repairAsync = null)
    {
        Instance = instance;
        _playAsync = playAsync;
        _openFolderAsync = openFolderAsync;
        _openSettingsAsync = openSettingsAsync;
        _repairAsync = repairAsync;
    }

    public MinecraftInstance Instance { get; }

    public string Name => Instance.Name;

    public string MinecraftVersion => Instance.MinecraftVersion;

    public string LoaderLabel => string.IsNullOrWhiteSpace(Instance.ModLoaderVersion)
        ? Instance.Type.ToString()
        : $"{Instance.Type} {Instance.ModLoaderVersion}";

    public string LastPlayedLabel => Instance.LastPlayed is { } lastPlayed
        ? $"Last played {lastPlayed.LocalDateTime:g}"
        : "Not played yet";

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

    public bool CanRepair => Instance.Type == InstanceType.CurseForge && _repairAsync is not null;

    [RelayCommand]
    private Task PlayAsync() => _playAsync(this);

    [RelayCommand]
    private Task OpenFolderAsync() => _openFolderAsync(this);

    [RelayCommand]
    private Task OpenSettingsAsync() => _openSettingsAsync(this);

    [RelayCommand(CanExecute = nameof(CanRepair))]
    private Task RepairAsync() => _repairAsync?.Invoke(this) ?? Task.CompletedTask;
}
