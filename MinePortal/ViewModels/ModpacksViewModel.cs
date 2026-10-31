using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpacksViewModel(
    ICurseForgeService curseForgeService,
    IModrinthService modrinthService,
    IRemoteImageService remoteImageService,
    ISettingsService settingsService,
    IModpackInstallDialogService installDialogService,
    INavigationService navigationService,
    IMinecraftService minecraftService) : PageViewModelBase("Browse"), IInitializableViewModel, IDisposable
{
    private const int PageSize = 25;
    private const string AnyFilter = "Any";

    private static readonly string[] CurseForgeCategories =
        ["All", "Adventure", "Exploration", "Kitchen Sink", "Magic", "Quests", "RPG", "Tech", "Vanilla+"];

    private static readonly string[] ModrinthCategories =
    [
        "All", "Adventure", "Challenging", "Combat", "Economy", "Kitchen Sink", "Lightweight", "Magic",
        "Multiplayer", "Optimization", "Quests", "Technology"
    ];

    private static readonly string[] FallbackMinecraftVersions =
    [
        AnyFilter, "1.21.4", "1.21.3", "1.21.1", "1.21", "1.20.6", "1.20.4", "1.20.1", "1.19.4", "1.19.2",
        "1.18.2", "1.16.5"
    ];

    private static readonly string[] ModLoaderFilters =
        [AnyFilter, "Fabric", "Forge", "NeoForge", "Quilt"];

    private CancellationTokenSource? _installCancellationSource;
    private bool _disposed;
    private int _resultOffset;
    private bool _suppressCategorySearch;
    private bool _suppressFilterSearch;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _selectedCategory = "All";

    [ObservableProperty]
    private string _selectedProvider = "CurseForge";

    [ObservableProperty]
    private string _selectedMinecraftVersion = AnyFilter;

    [ObservableProperty]
    private string _selectedModLoader = AnyFilter;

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

    [ObservableProperty]
    private bool _isLoadingOverview;

    public ObservableCollection<string> Providers { get; } = ["CurseForge", "Modrinth"];

    public ObservableCollection<string> Categories { get; } = new(CurseForgeCategories);

    public ObservableCollection<string> MinecraftVersions { get; } = new(FallbackMinecraftVersions);

    public ObservableCollection<string> ModLoaders { get; } = new(ModLoaderFilters);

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
        "Find a modpack, then install it into your Home library.";

    public string LoadingResultsLabel => $"Searching {SelectedProvider}…";

    public string ViewOnProviderLabel => $"View on {SelectedProvider}";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        await RestoreDiscoverStateAsync();
        await PopulateMinecraftVersionsAsync();
        await SearchAsync();
    }

    private async Task RestoreDiscoverStateAsync()
    {
        try
        {
            var settings = await settingsService.LoadAsync();
            _suppressCategorySearch = true;
            _suppressFilterSearch = true;
            try
            {
                if (!string.IsNullOrWhiteSpace(settings.DiscoverProvider)
                    && Providers.Contains(settings.DiscoverProvider))
                {
                    SelectedProvider = settings.DiscoverProvider;
                }

                RefreshCategoriesForProvider();
                SearchQuery = settings.DiscoverSearchQuery ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(settings.DiscoverCategory)
                    && Categories.Contains(settings.DiscoverCategory))
                {
                    SelectedCategory = settings.DiscoverCategory;
                }

                if (!string.IsNullOrWhiteSpace(settings.DiscoverMinecraftVersion))
                {
                    SelectedMinecraftVersion = settings.DiscoverMinecraftVersion;
                }

                if (!string.IsNullOrWhiteSpace(settings.DiscoverModLoader)
                    && ModLoaders.Contains(settings.DiscoverModLoader))
                {
                    SelectedModLoader = settings.DiscoverModLoader;
                }
            }
            finally
            {
                _suppressCategorySearch = false;
                _suppressFilterSearch = false;
            }
        }
        catch
        {
            // Discover restore is best-effort.
        }
    }

    private async Task PersistDiscoverStateAsync()
    {
        try
        {
            var settings = await settingsService.LoadAsync();
            settings.DiscoverProvider = SelectedProvider;
            settings.DiscoverSearchQuery = SearchQuery ?? string.Empty;
            settings.DiscoverCategory = SelectedCategory;
            settings.DiscoverMinecraftVersion = SelectedMinecraftVersion;
            settings.DiscoverModLoader = SelectedModLoader;
            await settingsService.SaveAsync(settings);
        }
        catch
        {
            // Discover persistence is best-effort.
        }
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

    public void RequestLoadMoreIfNeeded()
    {
        if (!CanLoadMoreResults())
        {
            return;
        }

        if (LoadMoreCommand.CanExecute(null))
        {
            LoadMoreCommand.Execute(null);
        }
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
            await PersistDiscoverStateAsync();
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

            var minecraftVersion = NormalizeOptionalFilter(SelectedMinecraftVersion);
            var modLoader = NormalizeOptionalFilter(SelectedModLoader);

            var results = IsCurseForgeProvider
                ? await curseForgeService.SearchModpacksAsync(
                    SearchQuery,
                    SelectedCategory,
                    _resultOffset,
                    PageSize,
                    minecraftVersion,
                    modLoader)
                : await modrinthService.SearchModpacksAsync(
                    SearchQuery,
                    SelectedCategory,
                    _resultOffset,
                    PageSize,
                    minecraftVersion,
                    modLoader);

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
        return SelectedModpack is not null && !IsBusy && !IsLoadingOverview;
    }

    private bool CanSearch()
    {
        return !IsBusy && !IsLoadingMore;
    }

    private async Task PopulateMinecraftVersionsAsync()
    {
        try
        {
            var versions = await minecraftService.GetAvailableVersionsAsync();
            var releaseIds = versions
                .Where(version => version.Type == MinecraftReleaseType.Release)
                .Select(version => version.Id)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(24)
                .ToList();

            if (releaseIds.Count == 0)
            {
                return;
            }

            _suppressFilterSearch = true;
            try
            {
                MinecraftVersions.Clear();
                MinecraftVersions.Add(AnyFilter);
                foreach (var id in releaseIds)
                {
                    MinecraftVersions.Add(id);
                }

                if (!MinecraftVersions.Contains(SelectedMinecraftVersion))
                {
                    SelectedMinecraftVersion = AnyFilter;
                }
            }
            finally
            {
                _suppressFilterSearch = false;
            }
        }
        catch
        {
            // Keep curated fallback versions.
        }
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

    private static string? NormalizeOptionalFilter(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Equals(AnyFilter, StringComparison.OrdinalIgnoreCase)
            ? null
            : value.Trim();

    partial void OnSelectedModpackChanged(ModpackCardViewModel? value)
    {
        InstallCommand.NotifyCanExecuteChanged();
        ShowOverviewCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasSelectedModpack));
    }

    [RelayCommand(CanExecute = nameof(CanShowOverview))]
    private async Task ShowOverviewAsync()
    {
        if (SelectedModpack is null)
        {
            return;
        }

        IsLoadingOverview = true;
        ClearError();
        StatusMessage = $"Loading overview for {SelectedModpack.Name}…";
        try
        {
            var card = SelectedModpack;
            string? html = null;
            string? websiteUrl = null;
            if (IsCurseForgeProvider && card.Modpack.CurseForgeProjectId > 0)
            {
                html = await curseForgeService.GetProjectDescriptionHtmlAsync(card.Modpack.CurseForgeProjectId);
                websiteUrl = await curseForgeService.GetProjectWebsiteUrlAsync(card.Modpack.CurseForgeProjectId);
            }
            else if (!string.IsNullOrWhiteSpace(card.Modpack.ModrinthProjectId))
            {
                html = await modrinthService.GetProjectDescriptionHtmlAsync(card.Modpack.ModrinthProjectId);
                websiteUrl = await modrinthService.GetProjectWebsiteUrlAsync(card.Modpack.ModrinthProjectId);
            }

            var summaryFallback = string.IsNullOrWhiteSpace(card.Summary)
                ? "<p>No short summary was returned for this pack.</p>"
                : $"<p>{System.Net.WebUtility.HtmlEncode(card.Summary)}</p>";
            var body = string.IsNullOrWhiteSpace(html) ? summaryFallback : html;
            if (!string.IsNullOrWhiteSpace(websiteUrl))
            {
                body +=
                    $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(websiteUrl)}\">Open on {SelectedProvider}</a></p>";
            }

            await installDialogService.ShowOverviewAsync(
                card.Name,
                card.Summary,
                OverviewHtmlDocument.Wrap(body, card.Name),
                websiteUrl);
            StatusMessage = $"Showing overview for {card.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = "Could not open pack overview.";
            ReportError($"Overview failed: {exception.Message}");
        }
        finally
        {
            IsLoadingOverview = false;
        }
    }

    private bool CanShowOverview() => SelectedModpack is not null && !IsBusy && !IsLoadingOverview;

    partial void OnIsLoadingOverviewChanged(bool value)
    {
        ShowOverviewCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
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

    partial void OnSelectedMinecraftVersionChanged(string value)
    {
        if (_suppressFilterSearch)
        {
            return;
        }

        _ = SearchAsync();
    }

    partial void OnSelectedModLoaderChanged(string value)
    {
        if (_suppressFilterSearch)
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
