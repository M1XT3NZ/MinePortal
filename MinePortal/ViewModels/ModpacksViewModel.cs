using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpacksViewModel(
    ICurseForgeService curseForgeService,
    IModrinthService modrinthService,
    IRemoteImageService remoteImageService,
    ISettingsService settingsService,
    IModpackInstallDialogService installDialogService,
    INavigationService navigationService) : PageViewModelBase("Discover"), IInitializableViewModel, IDisposable
{
    private const int PageSize = 25;

    private static readonly string[] CurseForgeCategories =
        ["All", "Adventure", "Exploration", "Kitchen Sink", "Magic", "Quests", "RPG", "Tech", "Vanilla+"];

    private static readonly string[] ModrinthCategories =
    [
        "All", "Adventure", "Challenging", "Combat", "Economy", "Kitchen Sink", "Lightweight", "Magic",
        "Multiplayer", "Optimization", "Quests", "Technology"
    ];

    private CancellationTokenSource? _installCancellationSource;
    private bool _disposed;
    private int _resultOffset;
    private bool _suppressCategorySearch;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _selectedCategory = "All";

    [ObservableProperty]
    private string _selectedProvider = "CurseForge";

    [ObservableProperty]
    private ModpackCardViewModel? _selectedModpack;

    [ObservableProperty]
    private string _statusMessage = "Browse CurseForge and Modrinth modpacks.";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isSearching;

    [ObservableProperty]
    private bool _canLoadMore;

    [ObservableProperty]
    private bool _isLoadingMore;

    public ObservableCollection<string> Providers { get; } = ["CurseForge", "Modrinth"];

    public ObservableCollection<string> Categories { get; } = new(CurseForgeCategories);

    public bool IsCurseForgeProvider => SelectedProvider == "CurseForge";

    public ObservableCollection<ModpackCardViewModel> Modpacks { get; } = [];

    public bool HasResults => Modpacks.Count > 0;

    public bool ShowLoadingResults => IsSearching && !HasResults;

    public bool ShowEmptyResults => !IsSearching && !HasResults && !HasError;

    public bool HasSelectedModpack => SelectedModpack is not null;

    public string ResultCountLabel => Modpacks.Count == 1
        ? "1 modpack"
        : $"{Modpacks.Count} modpacks";

    public string ProviderSubtitle =>
        "Search CurseForge or Modrinth and install packs straight into your library.";

    public string LoadingResultsLabel => $"Loading {SelectedProvider} modpacks...";

    public string ViewOnProviderLabel => $"View on {SelectedProvider}";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        await SearchAsync();
    }

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        await RunSearchAsync(reset: true);
    }

    [RelayCommand(CanExecute = nameof(CanLoadMoreResults))]
    private async Task LoadMoreAsync()
    {
        await RunSearchAsync(reset: false);
    }

    private bool CanLoadMoreResults() => CanLoadMore && !IsBusy && !IsLoadingMore;

    private async Task RunSearchAsync(bool reset)
    {
        ClearError();
        if (reset)
        {
            IsSearching = true;
            IsBusy = true;
            _resultOffset = 0;
            CanLoadMore = false;
            StatusMessage = $"Searching {SelectedProvider}...";
        }
        else
        {
            IsLoadingMore = true;
            StatusMessage = $"Loading more {SelectedProvider} modpacks...";
        }

        try
        {
            if (reset)
            {
                Modpacks.Clear();
                NotifyResultState();
            }

            var results = IsCurseForgeProvider
                ? await curseForgeService.SearchModpacksAsync(
                    SearchQuery,
                    SelectedCategory,
                    _resultOffset,
                    PageSize)
                : await modrinthService.SearchModpacksAsync(
                    SearchQuery,
                    SelectedCategory,
                    _resultOffset,
                    PageSize);

            foreach (var modpack in results)
            {
                var card = new ModpackCardViewModel(modpack, remoteImageService);
                Modpacks.Add(card);
                _ = card.LoadArtworkAsync();
            }

            _resultOffset += results.Count;
            CanLoadMore = results.Count >= PageSize;

            if (reset || SelectedModpack is null)
            {
                SelectedModpack = Modpacks.FirstOrDefault();
            }

            StatusMessage = HasResults
                ? (CanLoadMore
                    ? $"{ResultCountLabel} loaded. More available."
                    : $"{ResultCountLabel} found.")
                : $"No {SelectedProvider} modpacks matched this search.";
            NotifyResultState();
        }
        catch (Exception exception)
        {
            StatusMessage = reset ? "Search failed." : "Load more failed.";
            ReportError($"{SelectedProvider} search failed: {exception.Message}");
            NotifyResultState();
        }
        finally
        {
            IsSearching = false;
            IsBusy = false;
            IsLoadingMore = false;
            LoadMoreCommand.NotifyCanExecuteChanged();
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

        IsBusy = true;
        ClearError();

        try
        {
            StatusMessage = $"Preparing {SelectedModpack.Name} installation options...";
            var versions = IsCurseForgeProvider
                ? await curseForgeService.GetModpackFilesAsync(SelectedModpack.Modpack.CurseForgeProjectId)
                : await modrinthService.GetModpackVersionsAsync(SelectedModpack.Modpack.ModrinthProjectId);
            var settings = await settingsService.LoadAsync();
            var options = await installDialogService.ShowAsync(
                SelectedModpack.Modpack,
                versions,
                settings);
            if (options is null)
            {
                StatusMessage = "Modpack installation cancelled.";
                return;
            }

            var cancellationSource = new CancellationTokenSource();
            _installCancellationSource?.Dispose();
            _installCancellationSource = cancellationSource;
            OnPropertyChanged(nameof(CanCancelInstall));
            CancelInstallCommand.NotifyCanExecuteChanged();
            StatusMessage = $"Installing {options.Configuration.Name}. Progress is available on Downloads.";
            var instance = IsCurseForgeProvider
                ? await curseForgeService.InstallModpackAsync(SelectedModpack.Modpack, options, cancellationSource.Token)
                : await modrinthService.InstallModpackAsync(SelectedModpack.Modpack, options, cancellationSource.Token);
            StatusMessage = $"{instance.Name} installed.";
            navigationService.NavigateTo<HomeViewModel>(viewModel =>
            {
                viewModel.PendingSelectedInstanceId = instance.Id;
            });
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Modpack installation cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = "Installation failed.";
            ReportError($"Install failed: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
            _installCancellationSource?.Dispose();
            _installCancellationSource = null;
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

    [RelayCommand]
    private void OpenInBrowser()
    {
        if (SelectedModpack is null)
        {
            StatusMessage = "Select a modpack first.";
            return;
        }

        var url = SelectedModpack.Modpack.ModUrl;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            StatusMessage = "Failed to open modpack in browser.";
            ReportError($"Failed to open {url} in browser: {exception.Message}");
        }
    }

    private bool CanInstallSelectedModpack()
    {
        return SelectedModpack is not null && !IsBusy;
    }

    private bool CanSearch()
    {
        return !IsBusy && !IsLoadingMore;
    }

    private void RefreshCategoriesForProvider()
    {
        var source = IsCurseForgeProvider ? CurseForgeCategories : ModrinthCategories;
        _suppressCategorySearch = true;
        try
        {
            Categories.Clear();
            foreach (var category in source)
            {
                Categories.Add(category);
            }

            if (!Categories.Contains(SelectedCategory))
            {
                SelectedCategory = "All";
            }
        }
        finally
        {
            _suppressCategorySearch = false;
        }
    }

    partial void OnSelectedModpackChanged(ModpackCardViewModel? value)
    {
        InstallCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasSelectedModpack));
    }

    partial void OnSelectedProviderChanged(string value)
    {
        OnPropertyChanged(nameof(IsCurseForgeProvider));
        OnPropertyChanged(nameof(LoadingResultsLabel));
        OnPropertyChanged(nameof(ViewOnProviderLabel));
        RefreshCategoriesForProvider();
        _ = SearchAsync();
    }

    partial void OnSelectedCategoryChanged(string value)
    {
        if (_suppressCategorySearch)
        {
            return;
        }

        _ = SearchAsync();
    }

    partial void OnIsBusyChanged(bool value)
    {
        SearchCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        LoadMoreCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsSearchingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowLoadingResults));
        OnPropertyChanged(nameof(ShowEmptyResults));
    }

    partial void OnIsLoadingMoreChanged(bool value)
    {
        SearchCommand.NotifyCanExecuteChanged();
        LoadMoreCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanLoadMoreChanged(bool value)
    {
        LoadMoreCommand.NotifyCanExecuteChanged();
    }

    protected override void OnErrorStateChanged()
    {
        OnPropertyChanged(nameof(ShowEmptyResults));
    }

    private void NotifyResultState()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(ShowLoadingResults));
        OnPropertyChanged(nameof(ShowEmptyResults));
        OnPropertyChanged(nameof(ResultCountLabel));
        OnPropertyChanged(nameof(LoadingResultsLabel));
        LoadMoreCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _installCancellationSource?.Cancel();
        _installCancellationSource?.Dispose();
        _installCancellationSource = null;
    }
}
