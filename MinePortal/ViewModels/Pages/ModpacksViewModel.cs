using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public sealed partial class ModpacksViewModel(
    ICurseForgeService curseForgeService,
    IModrinthService modrinthService,
    IRemoteImageService remoteImageService,
    ISettingsService settingsService,
    IModpackInstallDialogService installDialogService,
    INavigationService navigationService,
    IMinecraftService minecraftService) : PageViewModelBase("Browse"), IInitializableViewModel, IDisposable
{
    private bool _subscribedToLanguageChanges;
    private const int PageSize = 25;
    private const int SearchDebounceMilliseconds = 350;
    private const string AnyFilter = "Any";

    private static readonly string[] FallbackCurseForgeCategories =
        ["All", "Adventure", "Exploration", "Kitchen Sink", "Magic", "Quests", "RPG", "Tech", "Vanilla+"];

    private static readonly string[] FallbackModrinthCategories =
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
    private CancellationTokenSource? _searchDebounceCancellationSource;
    private CancellationTokenSource? _searchCancellationSource;
    private CancellationTokenSource? _artworkCancellationSource;
    private readonly SemaphoreSlim _artworkGate = new(3, 3);
    private bool _disposed;
    private int _resultOffset;
    private bool _suppressCategorySearch;
    private bool _suppressFilterSearch;
    private bool _suppressSearchDebounce;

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
    private string _statusMessage = LocalizationLoader.Get(
        "Browse.StatusDefault",
        "Browse CurseForge and Modrinth modpacks.");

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

    public ObservableCollection<string> Categories { get; } = new(FallbackCurseForgeCategories);

    public ObservableCollection<string> MinecraftVersions { get; } = new(FallbackMinecraftVersions);

    public ObservableCollection<string> ModLoaders { get; } = new(ModLoaderFilters);

    public bool IsCurseForgeProvider => SelectedProvider == "CurseForge";

    public ObservableCollection<ModpackCardViewModel> Modpacks { get; } = [];

    public bool HasResults => Modpacks.Count > 0;

    public bool ShowLoadingResults => IsSearching && !HasResults;

    public bool ShowEmptyResults => !IsSearching && !HasResults && !HasError;

    public bool HasSelectedModpack => SelectedModpack is not null;

    public string ResultCountLabel => Modpacks.Count == 1
        ? LocalizationLoader.Get("Browse.ResultCountOne", "1 modpack")
        : LocalizationLoader.Format("Browse.ResultCountFormat", "{0} modpacks", Modpacks.Count);

    public string ProviderSubtitle =>
        LocalizationLoader.Get(
            "Browse.Subtitle",
            "Search CurseForge or Modrinth, then install a pack into Home.");

    public string ActiveFiltersSummary
    {
        get
        {
            var parts = new List<string> { SelectedProvider };
            if (!string.IsNullOrWhiteSpace(SelectedCategory)
                && !SelectedCategory.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(SelectedCategory);
            }

            if (!string.IsNullOrWhiteSpace(SelectedMinecraftVersion)
                && !SelectedMinecraftVersion.Equals(AnyFilter, StringComparison.OrdinalIgnoreCase))
            {
                parts.Add($"MC {SelectedMinecraftVersion}");
            }

            if (!string.IsNullOrWhiteSpace(SelectedModLoader)
                && !SelectedModLoader.Equals(AnyFilter, StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(SelectedModLoader);
            }

            return string.Join(" · ", parts);
        }
    }

    public string LoadingResultsLabel =>
        LocalizationLoader.Format("Browse.SearchingProvider", "Searching {0}…", SelectedProvider);

    public string ViewOnProviderLabel =>
        LocalizationLoader.Format("Browse.ViewOnProvider", "View on {0}", SelectedProvider);

    [RelayCommand]
    private async Task InitializeAsync()
    {
        EnsureLanguageSubscription();
        await RestoreDiscoverStateAsync();
        await PopulateMinecraftVersionsAsync();
        await RefreshCategoriesForProviderAsync();
        await SearchNowAsync();
    }

    private async Task RestoreDiscoverStateAsync()
    {
        try
        {
            var settings = await settingsService.LoadAsync();
            _suppressCategorySearch = true;
            _suppressFilterSearch = true;
            _suppressSearchDebounce = true;
            try
            {
                if (!string.IsNullOrWhiteSpace(settings.DiscoverProvider)
                    && Providers.Contains(settings.DiscoverProvider))
                {
                    SelectedProvider = settings.DiscoverProvider;
                }

                SearchQuery = settings.DiscoverSearchQuery ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(settings.DiscoverCategory))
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
                _suppressSearchDebounce = false;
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
        await SearchNowAsync();
    }

    [RelayCommand(CanExecute = nameof(CanLoadMoreResults))]
    private async Task LoadMoreAsync()
    {
        await RunSearchAsync(reset: false);
    }

    private async Task SearchNowAsync()
    {
        CancelSearchDebounce();
        await RunSearchAsync(reset: true);
    }

    private void ScheduleDebouncedSearch()
    {
        if (_suppressSearchDebounce || _disposed)
        {
            return;
        }

        var debounceSource = new CancellationTokenSource();
        _searchDebounceCancellationSource?.Cancel();
        _searchDebounceCancellationSource?.Dispose();
        _searchDebounceCancellationSource = debounceSource;
        CancelInFlightArtwork();
        _ = DebounceSearchAsync(debounceSource);
    }

    private async Task DebounceSearchAsync(CancellationTokenSource debounceSource)
    {
        try
        {
            await Task.Delay(SearchDebounceMilliseconds, debounceSource.Token);
            if (debounceSource.IsCancellationRequested || _disposed)
            {
                return;
            }

            await RunSearchAsync(reset: true);
        }
        catch (OperationCanceledException)
        {
            // Newer debounce or dispose cancelled this timer.
        }
    }

    private void CancelSearchDebounce()
    {
        _searchDebounceCancellationSource?.Cancel();
        _searchDebounceCancellationSource?.Dispose();
        _searchDebounceCancellationSource = null;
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
        var searchSource = new CancellationTokenSource();
        _searchCancellationSource?.Cancel();
        _searchCancellationSource?.Dispose();
        _searchCancellationSource = searchSource;
        var cancellationToken = searchSource.Token;

        if (reset)
        {
            IsSearching = true;
            IsBusy = true;
            _resultOffset = 0;
            CanLoadMore = false;
            StatusMessage = $"Searching {SelectedProvider}...";
            ResetArtworkCancellation(cancellationToken);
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
                    modLoader,
                    cancellationToken)
                : await modrinthService.SearchModpacksAsync(
                    SearchQuery,
                    SelectedCategory,
                    _resultOffset,
                    PageSize,
                    minecraftVersion,
                    modLoader,
                    cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            foreach (var modpack in results)
            {
                var card = new ModpackCardViewModel(modpack, remoteImageService);
                Modpacks.Add(card);
                var artworkToken = _artworkCancellationSource?.Token ?? cancellationToken;
                _ = LoadCardArtworkAsync(card, artworkToken);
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
        catch (OperationCanceledException)
        {
            // Superseded by a newer search.
        }
        catch (Exception exception)
        {
            StatusMessage = reset ? "Search failed." : "Load more failed.";
            ReportError($"{SelectedProvider} search failed: {exception.Message}");
            NotifyResultState();
        }
        finally
        {
            if (ReferenceEquals(_searchCancellationSource, searchSource))
            {
                IsSearching = false;
                IsBusy = false;
                IsLoadingMore = false;
                LoadMoreCommand.NotifyCanExecuteChanged();
            }

            searchSource.Dispose();
            if (ReferenceEquals(_searchCancellationSource, searchSource))
            {
                _searchCancellationSource = null;
            }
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

    private async Task RefreshCategoriesForProviderAsync()
    {
        IReadOnlyList<string> liveCategories;
        try
        {
            liveCategories = IsCurseForgeProvider
                ? await curseForgeService.GetModpackCategoriesAsync()
                : await modrinthService.GetModpackCategoriesAsync();
        }
        catch
        {
            liveCategories = IsCurseForgeProvider
                ? FallbackCurseForgeCategories.Skip(1).ToArray()
                : FallbackModrinthCategories.Skip(1).ToArray();
        }

        var previous = SelectedCategory;
        _suppressCategorySearch = true;
        try
        {
            Categories.Clear();
            Categories.Add("All");
            foreach (var category in liveCategories
                         .Where(name => !string.IsNullOrWhiteSpace(name)
                                        && !name.Equals("All", StringComparison.OrdinalIgnoreCase))
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
            {
                Categories.Add(category);
            }

            if (Categories.Contains(previous))
            {
                SelectedCategory = previous;
            }
            else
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

    partial void OnSearchQueryChanged(string value)
    {
        if (_suppressSearchDebounce)
        {
            return;
        }

        ScheduleDebouncedSearch();
    }

    partial void OnSelectedProviderChanged(string value)
    {
        OnPropertyChanged(nameof(IsCurseForgeProvider));
        OnPropertyChanged(nameof(LoadingResultsLabel));
        OnPropertyChanged(nameof(ViewOnProviderLabel));
        OnPropertyChanged(nameof(ActiveFiltersSummary));
        if (_suppressSearchDebounce)
        {
            return;
        }

        _ = RefreshCategoriesThenSearchAsync();
    }

    private async Task RefreshCategoriesThenSearchAsync()
    {
        await RefreshCategoriesForProviderAsync();
        await SearchNowAsync();
    }

    partial void OnSelectedCategoryChanged(string value)
    {
        OnPropertyChanged(nameof(ActiveFiltersSummary));
        if (_suppressCategorySearch)
        {
            return;
        }

        ScheduleDebouncedSearch();
    }

    partial void OnSelectedMinecraftVersionChanged(string value)
    {
        OnPropertyChanged(nameof(ActiveFiltersSummary));
        if (_suppressFilterSearch)
        {
            return;
        }

        ScheduleDebouncedSearch();
    }

    partial void OnSelectedModLoaderChanged(string value)
    {
        OnPropertyChanged(nameof(ActiveFiltersSummary));
        if (_suppressFilterSearch)
        {
            return;
        }

        ScheduleDebouncedSearch();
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
        OnPropertyChanged(nameof(ProviderSubtitle));
        OnPropertyChanged(nameof(LoadingResultsLabel));
        OnPropertyChanged(nameof(ViewOnProviderLabel));
        LoadMoreCommand.NotifyCanExecuteChanged();
    }

    private void EnsureLanguageSubscription()
    {
        if (_subscribedToLanguageChanges)
        {
            return;
        }

        _subscribedToLanguageChanges = true;
        LocalizationLoader.LanguageChanged += OnLanguageChanged;
        RefreshLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedChrome();

    private void RefreshLocalizedChrome()
    {
        OnPropertyChanged(nameof(ResultCountLabel));
        OnPropertyChanged(nameof(ProviderSubtitle));
        OnPropertyChanged(nameof(LoadingResultsLabel));
        OnPropertyChanged(nameof(ViewOnProviderLabel));
        OnPropertyChanged(nameof(ActiveFiltersSummary));
    }

    private void ResetArtworkCancellation(CancellationToken searchToken)
    {
        CancelInFlightArtwork();
        _artworkCancellationSource = CancellationTokenSource.CreateLinkedTokenSource(searchToken);
    }

    private void CancelInFlightArtwork()
    {
        _artworkCancellationSource?.Cancel();
        _artworkCancellationSource?.Dispose();
        _artworkCancellationSource = null;
    }

    private async Task LoadCardArtworkAsync(ModpackCardViewModel card, CancellationToken cancellationToken)
    {
        try
        {
            await _artworkGate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        try
        {
            if (_disposed)
            {
                return;
            }

            await card.LoadArtworkAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Artwork is optional; a newer search owns the gate.
        }
        finally
        {
            _artworkGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        LocalizationLoader.LanguageChanged -= OnLanguageChanged;
        _subscribedToLanguageChanges = false;
        CancelSearchDebounce();
        CancelInFlightArtwork();
        _searchCancellationSource?.Cancel();
        _searchCancellationSource?.Dispose();
        _searchCancellationSource = null;
        _installCancellationSource?.Cancel();
        _installCancellationSource?.Dispose();
        _installCancellationSource = null;
        _artworkGate.Dispose();
    }
}
