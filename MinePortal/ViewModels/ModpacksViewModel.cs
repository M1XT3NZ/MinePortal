using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpacksViewModel(
    ICurseForgeService curseForgeService,
    IRemoteImageService remoteImageService) : PageViewModelBase("Discover"), IInitializableViewModel
{
    private CancellationTokenSource? _installCancellationSource;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _selectedCategory = "All";

    [ObservableProperty]
    private ModpackCardViewModel? _selectedModpack;

    [ObservableProperty]
    private string _statusMessage = "Browse CurseForge modpacks.";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isSearching;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public ObservableCollection<string> Categories { get; } = ["All", "Adventure", "Exploration", "Kitchen Sink", "Magic", "Quests", "RPG", "Tech", "Vanilla+"];

    public ObservableCollection<ModpackCardViewModel> Modpacks { get; } = [];

    public bool HasResults => Modpacks.Count > 0;

    public bool ShowLoadingResults => IsSearching && !HasResults;

    public bool ShowEmptyResults => !IsSearching && !HasResults && !HasError;

    public bool HasSelectedModpack => SelectedModpack is not null;

    public string ResultCountLabel => Modpacks.Count == 1
        ? "1 modpack"
        : $"{Modpacks.Count} modpacks";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        await SearchAsync();
    }

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        HasError = false;
        ErrorMessage = string.Empty;
        IsSearching = true;
        IsBusy = true;
        StatusMessage = "Searching CurseForge...";

        try
        {
            Modpacks.Clear();
            NotifyResultState();
            foreach (var modpack in await curseForgeService.SearchModpacksAsync(SearchQuery, SelectedCategory))
            {
                var card = new ModpackCardViewModel(modpack, remoteImageService);
                Modpacks.Add(card);
                _ = card.LoadArtworkAsync();
            }

            SelectedModpack = Modpacks.FirstOrDefault();
            StatusMessage = HasResults
                ? $"{ResultCountLabel} found."
                : "No CurseForge modpacks matched this search.";
            NotifyResultState();
        }
        catch (Exception exception)
        {
            ErrorMessage = $"CurseForge search failed: {exception.Message}";
            HasError = true;
            StatusMessage = "Search failed.";
            NotifyResultState();
        }
        finally
        {
            IsSearching = false;
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallSelectedModpack))]
    private async Task InstallAsync()
    {
        if (SelectedModpack is null)
        {
            StatusMessage = "Select a modpack first.";
            return;
        }

        var cancellationSource = new CancellationTokenSource();
        _installCancellationSource?.Dispose();
        _installCancellationSource = cancellationSource;
        IsBusy = true;
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
        HasError = false;
        ErrorMessage = string.Empty;
        StatusMessage = $"Installing {SelectedModpack.Name}. Progress is available on Downloads.";

        try
        {
            var instance = await curseForgeService.InstallModpackAsync(SelectedModpack.Modpack, cancellationSource.Token);
            StatusMessage = $"{instance.Name} installed.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Modpack installation cancelled.";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Install failed: {exception.Message}";
            HasError = true;
            StatusMessage = "Installation failed.";
        }
        finally
        {
            IsBusy = false;
            if (ReferenceEquals(_installCancellationSource, cancellationSource))
            {
                cancellationSource.Dispose();
                _installCancellationSource = null;
            }

            OnPropertyChanged(nameof(CanCancelInstall));
            CancelInstallCommand.NotifyCanExecuteChanged();
        }
    }

    public bool CanCancelInstall => IsBusy
                                    && _installCancellationSource is { IsCancellationRequested: false };

    [RelayCommand(CanExecute = nameof(CanCancelInstall))]
    private void CancelInstall()
    {
        if (_installCancellationSource is not { IsCancellationRequested: false } cancellationSource)
        {
            return;
        }

        StatusMessage = "Cancelling modpack installation...";
        cancellationSource.Cancel();
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
    }

    private bool CanInstallSelectedModpack()
    {
        return SelectedModpack is not null && !IsBusy;
    }

    private bool CanSearch()
    {
        return !IsBusy;
    }

    [RelayCommand]
    private void DismissError()
    {
        HasError = false;
        ErrorMessage = string.Empty;
        NotifyResultState();
    }

    partial void OnSelectedModpackChanged(ModpackCardViewModel? value)
    {
        InstallCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasSelectedModpack));
    }

    partial void OnIsBusyChanged(bool value)
    {
        SearchCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsSearchingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowLoadingResults));
        OnPropertyChanged(nameof(ShowEmptyResults));
    }

    partial void OnHasErrorChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyResults));
    }

    private void NotifyResultState()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowLoadingResults));
        OnPropertyChanged(nameof(ShowEmptyResults));
        OnPropertyChanged(nameof(ResultCountLabel));
    }
}
