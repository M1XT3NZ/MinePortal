using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public enum InstanceDetailTab
{
    Overview,
    Mods,
    Screenshots,
    Servers
}

public sealed partial class ScreenshotItemViewModel : ObservableObject
{
    public ScreenshotItemViewModel(InstanceScreenshot screenshot)
    {
        Screenshot = screenshot;
    }

    public InstanceScreenshot Screenshot { get; }

    public string FileName => Screenshot.FileName;

    public string TakenAtLabel => Screenshot.TakenAtLabel;

    public string SizeLabel => Screenshot.SizeLabel;

    public bool HasThumbnail => Thumbnail is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThumbnail))]
    private IImage? _thumbnail;
}

public sealed partial class InstanceDetailViewModel : PageViewModelBase, IInitializableViewModel, IDisposable
{
    private static readonly Regex CurseForgeFolderIdRegex = new(
        @"cf-(?<projectId>\d+)-",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly IInstanceService _instanceService;
    private readonly ILauncherService _launcherService;
    private readonly ISettingsService _settingsService;
    private readonly ILaunchLogService _launchLogService;
    private readonly IJavaRuntimeInstaller _javaRuntimeInstaller;
    private readonly ICurseForgeService _curseForgeService;
    private readonly IModrinthService _modrinthService;
    private readonly IModLoaderPreparationService _modLoaderPreparationService;
    private readonly IConfirmationDialogService _confirmationDialogService;
    private readonly INavigationService _navigationService;
    private readonly IRemoteImageService _remoteImageService;
    private readonly IInstanceContentService _instanceContentService;
    private readonly IInstanceScreenshotService _instanceScreenshotService;
    private readonly IInstanceServerListService _instanceServerListService;
    private readonly IAppDataPaths _appDataPaths;
    private readonly ILauncherWindowService _launcherWindowService;
    private string? _instanceId;
    private bool _isSubscribedToLaunchEvents;
    private bool _contentLoaded;
    private bool _screenshotsLoaded;
    private bool _serversLoaded;
    private bool _restoreWindowOnGameExit;
    private bool _disposed;
    private CancellationTokenSource? _maintenanceCancellationSource;
    private CancellationTokenSource? _detailCancellationSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private string _pageTitle = "Instance";

    [ObservableProperty]
    private MinecraftInstance? _instance;

    [ObservableProperty]
    private IImage? _artwork;

    [ObservableProperty]
    private string _statusMessage = LocalizationLoader.Get("InstanceDetail.Loading", "Loading...");

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isOverviewBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyContent))]
    [NotifyPropertyChangedFor(nameof(ShowNoFilterMatches))]
    [NotifyPropertyChangedFor(nameof(ShowContentList))]
    private bool _isContentBusy;

    [ObservableProperty]
    private InstanceContentCategory _selectedContentCategory = InstanceContentCategory.Mods;

    [ObservableProperty]
    private InstanceDetailTab _selectedTab = InstanceDetailTab.Overview;

    [ObservableProperty]
    private string? _overviewDocumentPath;

    [ObservableProperty]
    private string? _overviewHtml;

    [ObservableProperty]
    private string? _packWebsiteUrl;

    [ObservableProperty]
    private string _contentStatusMessage = string.Empty;

    [ObservableProperty]
    private string _contentFilter = string.Empty;

    [ObservableProperty]
    private string _screenshotsStatusMessage = string.Empty;

    [ObservableProperty]
    private bool _isScreenshotsBusy;

    [ObservableProperty]
    private string _serversStatusMessage = string.Empty;

    [ObservableProperty]
    private bool _isServersBusy;

    [ObservableProperty]
    private string _draftServerName = string.Empty;

    [ObservableProperty]
    private string _draftServerAddress = string.Empty;

    [ObservableProperty]
    private bool _hasCrashReport;

    [ObservableProperty]
    private string _crashTitle = LocalizationLoader.Get("Home.CrashTitleDefault", "Minecraft closed unexpectedly.");

    [ObservableProperty]
    private string _crashMessage = string.Empty;

    [ObservableProperty]
    private string _crashLogPath = LocalizationLoader.Get("Home.NoLaunchLog", "No launch log yet.");

    [ObservableProperty]
    private bool _canInstallCompatibleJava;

    [ObservableProperty]
    private string? _compatibleJavaVersionId;

    [ObservableProperty]
    private bool _isScreenshotLightboxOpen;

    [ObservableProperty]
    private ScreenshotItemViewModel? _lightboxScreenshot;

    [ObservableProperty]
    private Avalonia.Media.IImage? _lightboxImage;

    public InstanceDetailViewModel(
        IInstanceService instanceService,
        ILauncherService launcherService,
        ISettingsService settingsService,
        ILaunchLogService launchLogService,
        IJavaRuntimeInstaller javaRuntimeInstaller,
        ICurseForgeService curseForgeService,
        IModrinthService modrinthService,
        IModLoaderPreparationService modLoaderPreparationService,
        IConfirmationDialogService confirmationDialogService,
        INavigationService navigationService,
        IRemoteImageService remoteImageService,
        IInstanceContentService instanceContentService,
        IInstanceScreenshotService instanceScreenshotService,
        IInstanceServerListService instanceServerListService,
        IAppDataPaths appDataPaths,
        ILauncherWindowService launcherWindowService)
        : base("Instance")
    {
        PageTitle = "Instance";
        _instanceService = instanceService;
        _launcherService = launcherService;
        _settingsService = settingsService;
        _launchLogService = launchLogService;
        _javaRuntimeInstaller = javaRuntimeInstaller;
        _curseForgeService = curseForgeService;
        _modrinthService = modrinthService;
        _modLoaderPreparationService = modLoaderPreparationService;
        _confirmationDialogService = confirmationDialogService;
        _navigationService = navigationService;
        _remoteImageService = remoteImageService;
        _instanceContentService = instanceContentService;
        _instanceScreenshotService = instanceScreenshotService;
        _instanceServerListService = instanceServerListService;
        _appDataPaths = appDataPaths;
        _launcherWindowService = launcherWindowService;
        LocalizationLoader.LanguageChanged += OnLanguageChanged;
        RefreshLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedChrome();

    private void RefreshLocalizedChrome()
    {
        OnPropertyChanged(nameof(ContentCategoryTitle));
        OnPropertyChanged(nameof(ContentEmptyMessage));
    }

    public void OpenForInstance(string instanceId)
    {
        _instanceId = instanceId;
    }

    public override string Title => PageTitle;

    public ObservableCollection<InstanceContentItem> Mods { get; } = [];

    public ObservableCollection<InstanceContentItem> ResourcePacks { get; } = [];

    public ObservableCollection<InstanceContentItem> ShaderPacks { get; } = [];

    public ObservableCollection<InstanceContentItem> Worlds { get; } = [];

    public ObservableCollection<InstanceContentItem> FilteredContentItems { get; } = [];

    public ObservableCollection<ScreenshotItemViewModel> Screenshots { get; } = [];

    public ObservableCollection<InstanceServerEntry> Servers { get; } = [];

    public bool HasArtwork => Artwork is not null;

    public bool HasUpdate => Instance?.HasUpdate == true;

    public bool IsCurseForge => Instance?.Type == InstanceType.CurseForge;

    public bool IsModrinth => Instance?.Type == InstanceType.Modrinth;

    public bool IsManagedModpack =>
        Instance?.Type is InstanceType.CurseForge or InstanceType.Modrinth;

    public bool CanCheckUpdates => IsManagedModpack && !IsBusy;

    public bool CanInstallUpdate => IsManagedModpack && HasUpdate && !IsBusy;

    public bool CanRepair => IsManagedModpack && !IsBusy;

    public bool CanPlay => Instance is not null && !IsBusy;

    public bool CanOpenPackWebsite => !string.IsNullOrWhiteSpace(PackWebsiteUrl);

    public bool CanOpenOverviewInBrowser => CanOpenPackWebsite;

    public bool CanShowDiagnosticsActions => Instance is not null && HasCrashReport;

    [ObservableProperty]
    private bool _showOverviewPlainFallback;

    [ObservableProperty]
    private string _overviewPlainText = string.Empty;

    public bool IsModsCategory => SelectedContentCategory == InstanceContentCategory.Mods;

    public bool IsResourcePacksCategory => SelectedContentCategory == InstanceContentCategory.ResourcePacks;

    public bool IsShaderPacksCategory => SelectedContentCategory == InstanceContentCategory.ShaderPacks;

    public bool IsWorldsCategory => SelectedContentCategory == InstanceContentCategory.Worlds;

    public string ContentCategoryTitle => SelectedContentCategory switch
    {
        InstanceContentCategory.Mods => LocalizationLoader.Get("InstanceDetail.Category.Mods", "Mods"),
        InstanceContentCategory.ResourcePacks => LocalizationLoader.Get("InstanceDetail.Category.ResourcePacks", "Resource packs"),
        InstanceContentCategory.ShaderPacks => LocalizationLoader.Get("InstanceDetail.Category.ShaderPacks", "Shader packs"),
        InstanceContentCategory.Worlds => LocalizationLoader.Get("InstanceDetail.Category.Worlds", "Worlds"),
        _ => LocalizationLoader.Get("InstanceDetail.Category.Content", "Content")
    };

    public string ContentEmptyMessage => SelectedContentCategory switch
    {
        InstanceContentCategory.Mods => LocalizationLoader.Get("InstanceDetail.Empty.Mods", "No mods found in this instance."),
        InstanceContentCategory.ResourcePacks => LocalizationLoader.Get("InstanceDetail.Empty.ResourcePacks", "No resource packs found in this instance."),
        InstanceContentCategory.ShaderPacks => LocalizationLoader.Get("InstanceDetail.Empty.ShaderPacks", "No shader packs found in this instance."),
        InstanceContentCategory.Worlds => LocalizationLoader.Get("InstanceDetail.Empty.Worlds", "No worlds found in this instance."),
        _ => LocalizationLoader.Get("InstanceDetail.Empty.Content", "No items found.")
    };

    public int CurrentCategoryItemCount => SelectedContentCategory switch
    {
        InstanceContentCategory.Mods => Mods.Count,
        InstanceContentCategory.ResourcePacks => ResourcePacks.Count,
        InstanceContentCategory.ShaderPacks => ShaderPacks.Count,
        InstanceContentCategory.Worlds => Worlds.Count,
        _ => 0
    };

    public bool ShowEmptyContent => !IsContentBusy && CurrentCategoryItemCount == 0;

    public bool ShowNoFilterMatches => !IsContentBusy && CurrentCategoryItemCount > 0 && FilteredContentItems.Count == 0;

    public bool ShowContentList => !IsContentBusy && FilteredContentItems.Count > 0;

    public string VersionBadge => Instance is null
        ? string.Empty
        : $"Minecraft {Instance.MinecraftVersion}";

    public string LoaderBadge => Instance is null
        ? string.Empty
        : string.IsNullOrWhiteSpace(Instance.ModLoaderVersion)
            ? Instance.Type.ToString()
            : $"{Instance.Type} {Instance.ModLoaderVersion}";

    public bool HasLastPlayed => Instance?.LastPlayed is not null;

    public string LastPlayedLabel => Instance?.LastPlayed is { } lastPlayed
        ? LocalizationLoader.Format(
            "Detail.LastPlayedFormat",
            "Last played {0:g}",
            lastPlayed.LocalDateTime)
        : string.Empty;

    public bool HasPlayTime => Instance is { TotalPlayTimeSeconds: > 0 };

    public string PlayTimeLabel => HasPlayTime
        ? LocalizationLoader.Format(
            "Detail.PlayTimeFormat",
            "Played {0}",
            PlayTimeFormatter.Format(Instance!.TotalPlayTimeSeconds))
        : string.Empty;

    public bool IsOverviewTab => SelectedTab == InstanceDetailTab.Overview;

    public bool IsModsTab => SelectedTab == InstanceDetailTab.Mods;

    public bool IsScreenshotsTab => SelectedTab == InstanceDetailTab.Screenshots;

    public bool IsServersTab => SelectedTab == InstanceDetailTab.Servers;

    public bool ShowEmptyScreenshots => !IsScreenshotsBusy && Screenshots.Count == 0;

    public bool ShowEmptyServers => !IsServersBusy && Servers.Count == 0;

    public bool CanCancelMaintenance => IsBusy
                                        && _maintenanceCancellationSource is { IsCancellationRequested: false };

    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(_instanceId))
        {
            StatusMessage = "No instance selected.";
            return;
        }

        SubscribeToLaunchEvents();
        ResetDetailCancellation();
        IsBusy = true;
        _contentLoaded = false;
        _screenshotsLoaded = false;
        _serversLoaded = false;
        Mods.Clear();
        ResourcePacks.Clear();
        ShaderPacks.Clear();
        Worlds.Clear();
        FilteredContentItems.Clear();
        Screenshots.Clear();
        Servers.Clear();
        ContentFilter = string.Empty;
        SelectedContentCategory = InstanceContentCategory.Mods;
        try
        {
            await ReloadInstanceAsync();
            if (Instance is null)
            {
                StatusMessage = "The selected instance no longer exists.";
                return;
            }

            PageTitle = Instance.Name;
            StatusMessage = LocalizationLoader.Get("InstanceDetail.Ready", "Ready.");
            SelectedTab = InstanceDetailTab.Overview;
            _ = LoadArtworkAsync();
            await LoadOverviewAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open instance: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Back()
    {
        _navigationService.NavigateTo<HomeViewModel>(viewModel =>
        {
            viewModel.PendingSelectedInstanceId = _instanceId;
        });
    }

    [RelayCommand]
    private void SelectOverviewTab() => SelectedTab = InstanceDetailTab.Overview;

    [RelayCommand]
    private async Task SelectModsTabAsync()
    {
        SelectedTab = InstanceDetailTab.Mods;
        if (!_contentLoaded)
        {
            await LoadContentAsync();
        }
    }

    [RelayCommand]
    private void ShowContentCategory(string? categoryName)
    {
        if (!Enum.TryParse<InstanceContentCategory>(categoryName, ignoreCase: true, out var category))
        {
            return;
        }

        SelectedContentCategory = category;
    }

    [RelayCommand]
    private async Task SelectScreenshotsTabAsync()
    {
        SelectedTab = InstanceDetailTab.Screenshots;
        if (!_screenshotsLoaded)
        {
            await LoadScreenshotsAsync();
        }
    }

    [RelayCommand]
    private async Task SelectServersTabAsync()
    {
        SelectedTab = InstanceDetailTab.Servers;
        if (!_serversLoaded)
        {
            await LoadServersAsync();
        }
    }

    [RelayCommand]
    private void OpenSettings()
    {
        if (Instance is null)
        {
            return;
        }

        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel =>
            viewModel.OpenForEdit(Instance.Id, returnToDetailInstanceId: Instance.Id));
    }

    [RelayCommand]
    private void ManageContent()
    {
        if (Instance is null)
        {
            return;
        }

        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel =>
            viewModel.OpenForEdit(
                Instance.Id,
                returnToDetailInstanceId: Instance.Id,
                initialSection: InstanceEditorSection.Content));
    }

    [RelayCommand(CanExecute = nameof(CanOpenPackWebsite))]
    private void OpenPackWebsite()
    {
        if (string.IsNullOrWhiteSpace(PackWebsiteUrl))
        {
            return;
        }

        OpenPath(PackWebsiteUrl);
    }

    [RelayCommand(CanExecute = nameof(CanOpenOverviewInBrowser))]
    private void OpenOverviewInBrowser() => OpenPackWebsite();

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (Instance is null || IsBusy)
        {
            return;
        }

        try
        {
            HasCrashReport = false;
            CanInstallCompatibleJava = false;
            CompatibleJavaVersionId = null;
            StatusMessage = $"Launching {Instance.Name}...";
            var settings = await _settingsService.LoadAsync();
            await _launcherService.LaunchAsync(Instance, settings);
            StatusMessage = $"{Instance.Name} process started.";
            ApplyPostLaunchWindowBehavior(settings);
        }
        catch (JavaCompatibilityException exception)
        {
            StatusMessage = exception.Message;
            ReportError(exception.Message);
            CrashTitle = "Java compatibility";
            CrashMessage = exception.Message;
            HasCrashReport = true;
            CanInstallCompatibleJava = !string.IsNullOrWhiteSpace(exception.MinecraftVersionId);
            CompatibleJavaVersionId = exception.MinecraftVersionId;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Launch failed: {exception.Message}";
            ReportError(StatusMessage);
            CrashTitle = "Launch failed.";
            CrashMessage = exception.Message;
            var log = await _launchLogService.GetLatestLogAsync(Instance);
            CrashLogPath = log?.Path ?? LocalizationLoader.Get("Home.NoLaunchLog", "No launch log yet.");
            HasCrashReport = true;
        }
    }

    private void ApplyPostLaunchWindowBehavior(LauncherSettings settings)
    {
        _restoreWindowOnGameExit = false;
        if (settings.CloseLauncherAfterGameStarts)
        {
            _launcherWindowService.Shutdown();
            return;
        }

        if (settings.MinimizeLauncherWhilePlaying)
        {
            _restoreWindowOnGameExit = true;
            _launcherWindowService.Minimize();
        }
    }

    [RelayCommand(CanExecute = nameof(CanShowDiagnosticsActions))]
    private async Task OpenLatestLogAsync()
    {
        if (Instance is null)
        {
            return;
        }

        try
        {
            await _launchLogService.OpenLatestLogAsync(Instance);
            StatusMessage = $"Opened latest launch log for {Instance.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open launch log: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanShowDiagnosticsActions))]
    private async Task CopyLikelyErrorAsync()
    {
        if (Instance is null)
        {
            return;
        }

        try
        {
            var text = await _launchLogService.ReadLikelyErrorAsync(Instance, 80);
            if (string.IsNullOrWhiteSpace(text))
            {
                StatusMessage = $"No launch log exists for {Instance.Name}.";
                return;
            }

            await _launchLogService.CopyTextAsync(text);
            StatusMessage = "Copied likely launch error.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not copy launch error: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (Instance is null)
        {
            return;
        }

        var settings = await _settingsService.LoadAsync();
        var path = string.IsNullOrWhiteSpace(Instance.GameDirectory)
            ? settings.MinecraftDirectory
            : Instance.GameDirectory;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            StatusMessage = "Instance folder is not available yet.";
            return;
        }

        OpenPath(path);
        StatusMessage = $"Opened folder for {Instance.Name}.";
    }

    [RelayCommand]
    private async Task RefreshContentAsync() => await LoadContentAsync();

    [RelayCommand]
    private async Task ToggleContentItemAsync(InstanceContentItem? item)
    {
        if (Instance is null || item is null || !item.CanToggle)
        {
            return;
        }

        try
        {
            await _instanceContentService.SetEnabledAsync(Instance, item, !item.IsEnabled);
            await LoadContentAsync();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not toggle {ContentCategoryTitle.ToLowerInvariant()}: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task RevealContentItemAsync(InstanceContentItem? item)
    {
        if (Instance is null || item is null)
        {
            return;
        }

        try
        {
            await _instanceContentService.RevealAsync(Instance, item);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not show item: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckUpdates))]
    private async Task CheckUpdatesAsync()
    {
        if (Instance is null)
        {
            return;
        }

        var cancellationToken = BeginMaintenance();
        ClearError();
        IsBusy = true;
        try
        {
            StatusMessage = $"Checking updates for {Instance.Name}...";
            Instance = await CheckUpdatesForInstanceAsync(Instance, cancellationToken);
            NotifyInstanceDerived();
            StatusMessage = Instance.HasUpdate
                ? $"{Instance.Name} has an available update."
                : $"{Instance.Name} is up to date.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Update check cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update check failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenance();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallUpdate))]
    private async Task InstallUpdateAsync()
    {
        if (Instance is null)
        {
            return;
        }

        ClearError();
        try
        {
            StatusMessage = $"Loading update details for {Instance.Name}...";
            var preview = await GetUpdatePreviewForInstanceAsync(Instance);
            if (preview is null)
            {
                StatusMessage = $"{Instance.Name} is already up to date.";
                Instance = await CheckUpdatesForInstanceAsync(Instance, CancellationToken.None);
                NotifyInstanceDerived();
                return;
            }

            if (!await _confirmationDialogService.ConfirmPackUpdateAsync(preview))
            {
                StatusMessage = "Update cancelled.";
                return;
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not load update details: {exception.Message}";
            ReportError(StatusMessage);
            return;
        }

        var cancellationToken = BeginMaintenance();
        IsBusy = true;
        try
        {
            StatusMessage = $"Installing update for {Instance.Name}...";
            Instance = await InstallUpdateForInstanceAsync(Instance, cancellationToken);
            NotifyInstanceDerived();
            await RefreshAfterMaintenanceAsync();
            StatusMessage = $"{Instance.Name} updated.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Update installation cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update install failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenance();
        }
    }

    private Task<PackUpdatePreview?> GetUpdatePreviewForInstanceAsync(MinecraftInstance instance) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.GetUpdatePreviewAsync(instance)
            : _curseForgeService.GetUpdatePreviewAsync(instance);

    [RelayCommand(CanExecute = nameof(CanRepair))]
    private async Task RepairAsync()
    {
        if (Instance is null)
        {
            return;
        }

        var cancellationToken = BeginMaintenance();
        ClearError();
        IsBusy = true;
        try
        {
            StatusMessage = $"Repairing {Instance.Name}...";
            Instance = await RepairForInstanceAsync(Instance, cancellationToken);
            var settings = await _settingsService.LoadAsync(cancellationToken);
            await _modLoaderPreparationService.PrepareModLoaderAsync(Instance, settings, cancellationToken);
            NotifyInstanceDerived();
            await RefreshAfterMaintenanceAsync();
            StatusMessage = $"{Instance.Name} repair completed.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Repair cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Repair failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenance();
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Instance is null)
        {
            return;
        }

        var name = Instance.Name;
        if (!await _confirmationDialogService.ConfirmInstanceDeletionAsync(name))
        {
            return;
        }

        ClearError();
        IsBusy = true;
        try
        {
            await _instanceService.DeleteInstanceAsync(Instance.Id);
            StatusMessage = $"Deleted {name}.";
            _navigationService.NavigateTo<HomeViewModel>();
        }
        catch (Exception exception)
        {
            StatusMessage = $"Delete failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallCompatibleJavaRuntime))]
    private async Task InstallCompatibleJavaAsync()
    {
        if (string.IsNullOrWhiteSpace(CompatibleJavaVersionId))
        {
            return;
        }

        try
        {
            StatusMessage = $"Installing Java runtime for Minecraft {CompatibleJavaVersionId}...";
            await _javaRuntimeInstaller.InstallRuntimeForVersionAsync(CompatibleJavaVersionId);
            CanInstallCompatibleJava = false;
            StatusMessage = $"Java runtime for Minecraft {CompatibleJavaVersionId} installed. Try launching again.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Java install failed: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private void DismissCrashReport()
    {
        HasCrashReport = false;
        CanInstallCompatibleJava = false;
        CompatibleJavaVersionId = null;
    }

    [RelayCommand]
    private void OpenSupport()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Constants.SupportUrl) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open Support: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelMaintenance))]
    private void CancelMaintenance()
    {
        _maintenanceCancellationSource?.Cancel();
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        LocalizationLoader.LanguageChanged -= OnLanguageChanged;
        UnsubscribeFromLaunchEvents();
        // Keep repair/update running after navigate-away; cancel from Downloads.
        // EndMaintenance disposes the CTS when the task finishes.
        _detailCancellationSource?.Cancel();
        _detailCancellationSource?.Dispose();
        _detailCancellationSource = null;
    }

    private bool CanInstallCompatibleJavaRuntime() => CanInstallCompatibleJava;

    partial void OnCanInstallCompatibleJavaChanged(bool value) =>
        InstallCompatibleJavaCommand.NotifyCanExecuteChanged();

    partial void OnPackWebsiteUrlChanged(string? value)
    {
        OpenPackWebsiteCommand.NotifyCanExecuteChanged();
        OpenOverviewInBrowserCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanOpenPackWebsite));
        OnPropertyChanged(nameof(CanOpenOverviewInBrowser));
    }

    partial void OnSelectedTabChanged(InstanceDetailTab value)
    {
        OnPropertyChanged(nameof(IsOverviewTab));
        OnPropertyChanged(nameof(IsModsTab));
        OnPropertyChanged(nameof(IsScreenshotsTab));
        OnPropertyChanged(nameof(IsServersTab));
    }

    partial void OnArtworkChanged(IImage? value) => OnPropertyChanged(nameof(HasArtwork));

    partial void OnInstanceChanged(MinecraftInstance? value)
    {
        NotifyInstanceDerived();
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanShowDiagnosticsActions));
        PlayCommand.NotifyCanExecuteChanged();
        OpenLatestLogCommand.NotifyCanExecuteChanged();
        CopyLikelyErrorCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsContentBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyContent));
        OnPropertyChanged(nameof(ShowNoFilterMatches));
        OnPropertyChanged(nameof(ShowContentList));
    }

    partial void OnContentFilterChanged(string value) => ApplyContentFilter();

    partial void OnSelectedContentCategoryChanged(InstanceContentCategory value)
    {
        OnPropertyChanged(nameof(IsModsCategory));
        OnPropertyChanged(nameof(IsResourcePacksCategory));
        OnPropertyChanged(nameof(IsShaderPacksCategory));
        OnPropertyChanged(nameof(IsWorldsCategory));
        OnPropertyChanged(nameof(ContentCategoryTitle));
        OnPropertyChanged(nameof(ContentEmptyMessage));
        OnPropertyChanged(nameof(CurrentCategoryItemCount));
        OnPropertyChanged(nameof(ShowEmptyContent));
        ApplyContentFilter();
    }

    partial void OnHasCrashReportChanged(bool value)
    {
        OnPropertyChanged(nameof(CanShowDiagnosticsActions));
        OpenLatestLogCommand.NotifyCanExecuteChanged();
        CopyLikelyErrorCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCancelMaintenance));
        OnPropertyChanged(nameof(CanPlay));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CanInstallUpdate));
        OnPropertyChanged(nameof(CanRepair));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        PlayCommand.NotifyCanExecuteChanged();
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        InstallUpdateCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
    }

    private async Task ReloadInstanceAsync()
    {
        var instances = await _instanceService.GetInstancesAsync();
        Instance = instances.FirstOrDefault(candidate => candidate.Id == _instanceId);
    }

    private async Task LoadArtworkAsync()
    {
        try
        {
            Artwork = await _remoteImageService.LoadAsync(Instance?.IconUrl, Instance?.IconPath);
        }
        catch
        {
            Artwork = null;
        }
    }

    private async Task LoadOverviewAsync()
    {
        if (Instance is null)
        {
            return;
        }

        IsOverviewBusy = true;
        PackWebsiteUrl = null;
        var cancellationToken = DetailCancellationToken;
        try
        {
            var projectId = ResolveCurseForgeProjectId(Instance);
            string? html = null;
            string? websiteUrl = null;

            if (projectId > 0)
            {
                html = await _curseForgeService.GetProjectDescriptionHtmlAsync(projectId, cancellationToken);
                websiteUrl = await _curseForgeService.GetProjectWebsiteUrlAsync(projectId, cancellationToken);
            }
            else if (!string.IsNullOrWhiteSpace(Instance.ModrinthProjectId))
            {
                html = await _modrinthService.GetProjectDescriptionHtmlAsync(Instance.ModrinthProjectId, cancellationToken);
                websiteUrl = await _modrinthService.GetProjectWebsiteUrlAsync(Instance.ModrinthProjectId, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            PackWebsiteUrl = websiteUrl;

            var body = BuildOverviewBody(html, websiteUrl, projectId, Instance.ModrinthProjectId);
            await PublishOverviewDocumentAsync(body, Instance.Name);
        }
        catch (OperationCanceledException)
        {
            // Left the detail page while overview was loading.
        }
        catch (Exception exception)
        {
            await PublishOverviewDocumentAsync(
                $"<p>Couldn't load pack overview: {System.Net.WebUtility.HtmlEncode(exception.Message)}</p>",
                Instance.Name);
        }
        finally
        {
            IsOverviewBusy = false;
        }
    }

    private static string BuildOverviewBody(
        string? descriptionHtml,
        string? websiteUrl,
        int curseForgeProjectId,
        string? modrinthProjectId)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(descriptionHtml))
        {
            parts.Add(descriptionHtml);
        }
        else if (curseForgeProjectId > 0 || !string.IsNullOrWhiteSpace(modrinthProjectId))
        {
            parts.Add("<p>Couldn't load this pack's overview from CurseForge/Modrinth right now.</p>");
        }
        else
        {
            parts.Add("<p>No pack description is available for this instance.</p>");
        }

        if (!string.IsNullOrWhiteSpace(websiteUrl))
        {
            parts.Add(
                $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(websiteUrl)}\">Open on the provider website</a></p>");
        }

        return string.Join(Environment.NewLine, parts);
    }

    private async Task PublishOverviewDocumentAsync(string bodyHtml, string title)
    {
        OverviewDocumentPath = await WriteOverviewDocumentAsync(bodyHtml, title);
        OverviewHtml = OverviewHtmlDocument.Wrap(bodyHtml, title);
        OverviewPlainText = OverviewHtmlDocument.ToPlainText(bodyHtml);
        ShowOverviewPlainFallback = false;
    }

    private async Task RefreshAfterMaintenanceAsync()
    {
        _contentLoaded = false;
        Mods.Clear();
        ResourcePacks.Clear();
        ShaderPacks.Clear();
        Worlds.Clear();
        FilteredContentItems.Clear();
        OnPropertyChanged(nameof(ShowEmptyContent));
        OnPropertyChanged(nameof(ShowNoFilterMatches));
        await LoadOverviewAsync();
        if (SelectedTab == InstanceDetailTab.Mods)
        {
            await LoadContentAsync();
        }
    }

    private async Task LoadContentAsync()
    {
        if (Instance is null)
        {
            return;
        }

        IsContentBusy = true;
        ContentStatusMessage = $"Listing {ContentCategoryTitle.ToLowerInvariant()}...";
        var cancellationToken = DetailCancellationToken;
        try
        {
            var snapshot = await _instanceContentService.GetSnapshotAsync(Instance, includeSizes: false, cancellationToken);
            Mods.Clear();
            foreach (var mod in snapshot.Mods)
            {
                Mods.Add(mod);
            }

            ResourcePacks.Clear();
            foreach (var pack in snapshot.ResourcePacks)
            {
                ResourcePacks.Add(pack);
            }

            ShaderPacks.Clear();
            foreach (var pack in snapshot.ShaderPacks)
            {
                ShaderPacks.Add(pack);
            }

            Worlds.Clear();
            foreach (var world in snapshot.Worlds)
            {
                Worlds.Add(world);
            }

            _contentLoaded = true;
            ApplyContentFilter();
            OnPropertyChanged(nameof(CurrentCategoryItemCount));
            OnPropertyChanged(nameof(ShowEmptyContent));
        }
        catch (OperationCanceledException)
        {
            // Detail page closed or tab switched away.
        }
        catch (Exception exception)
        {
            ContentStatusMessage = $"Could not list content: {exception.Message}";
            ReportError(ContentStatusMessage);
        }
        finally
        {
            IsContentBusy = false;
            OnPropertyChanged(nameof(ShowEmptyContent));
            OnPropertyChanged(nameof(ShowNoFilterMatches));
        }
    }

    [RelayCommand]
    private async Task RefreshScreenshotsAsync() => await LoadScreenshotsAsync();

    [RelayCommand]
    private async Task OpenScreenshotsFolderAsync()
    {
        if (Instance is null)
        {
            return;
        }

        try
        {
            await _instanceScreenshotService.OpenScreenshotsFolderAsync(Instance);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open screenshots folder: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task RevealScreenshotAsync(ScreenshotItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            await _instanceScreenshotService.RevealAsync(item.Screenshot);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open screenshot: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    public bool CanNavigateLightboxPrevious
    {
        get
        {
            if (LightboxScreenshot is null)
            {
                return false;
            }

            return Screenshots.IndexOf(LightboxScreenshot) > 0;
        }
    }

    public bool CanNavigateLightboxNext
    {
        get
        {
            if (LightboxScreenshot is null)
            {
                return false;
            }

            var index = Screenshots.IndexOf(LightboxScreenshot);
            return index >= 0 && index < Screenshots.Count - 1;
        }
    }

    [RelayCommand]
    private async Task OpenScreenshotLightboxAsync(ScreenshotItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        await ShowLightboxAsync(item);
    }

    [RelayCommand]
    private void CloseScreenshotLightbox()
    {
        IsScreenshotLightboxOpen = false;
        LightboxScreenshot = null;
        LightboxImage = null;
        OnPropertyChanged(nameof(CanNavigateLightboxPrevious));
        OnPropertyChanged(nameof(CanNavigateLightboxNext));
        LightboxPreviousCommand.NotifyCanExecuteChanged();
        LightboxNextCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanNavigateLightboxPrevious))]
    private async Task LightboxPreviousAsync()
    {
        if (LightboxScreenshot is null)
        {
            return;
        }

        var index = Screenshots.IndexOf(LightboxScreenshot);
        if (index <= 0)
        {
            return;
        }

        await ShowLightboxAsync(Screenshots[index - 1]);
    }

    [RelayCommand(CanExecute = nameof(CanNavigateLightboxNext))]
    private async Task LightboxNextAsync()
    {
        if (LightboxScreenshot is null)
        {
            return;
        }

        var index = Screenshots.IndexOf(LightboxScreenshot);
        if (index < 0 || index >= Screenshots.Count - 1)
        {
            return;
        }

        await ShowLightboxAsync(Screenshots[index + 1]);
    }

    private async Task ShowLightboxAsync(ScreenshotItemViewModel item)
    {
        LightboxScreenshot = item;
        IsScreenshotLightboxOpen = true;
        LightboxImage = item.Thumbnail;
        OnPropertyChanged(nameof(CanNavigateLightboxPrevious));
        OnPropertyChanged(nameof(CanNavigateLightboxNext));
        LightboxPreviousCommand.NotifyCanExecuteChanged();
        LightboxNextCommand.NotifyCanExecuteChanged();

        try
        {
            if (!string.IsNullOrWhiteSpace(item.Screenshot.Path) && File.Exists(item.Screenshot.Path))
            {
                await using var stream = File.OpenRead(item.Screenshot.Path);
                LightboxImage = new Avalonia.Media.Imaging.Bitmap(stream);
            }
        }
        catch
        {
            // Keep thumbnail if full image cannot be decoded.
        }
    }

    [RelayCommand]
    private async Task RefreshServersAsync() => await LoadServersAsync();

    [RelayCommand]
    private void AddServer()
    {
        if (string.IsNullOrWhiteSpace(DraftServerAddress))
        {
            ServersStatusMessage = "Enter a server address.";
            return;
        }

        Servers.Add(new InstanceServerEntry(
            string.IsNullOrWhiteSpace(DraftServerName) ? DraftServerAddress.Trim() : DraftServerName.Trim(),
            DraftServerAddress.Trim()));
        DraftServerName = string.Empty;
        DraftServerAddress = string.Empty;
        OnPropertyChanged(nameof(ShowEmptyServers));
        ServersStatusMessage = $"{Servers.Count} servers (unsaved).";
    }

    [RelayCommand]
    private void RemoveServer(InstanceServerEntry? server)
    {
        if (server is null)
        {
            return;
        }

        Servers.Remove(server);
        OnPropertyChanged(nameof(ShowEmptyServers));
        ServersStatusMessage = $"{Servers.Count} servers (unsaved).";
    }

    [RelayCommand]
    private async Task SaveServersAsync()
    {
        if (Instance is null)
        {
            return;
        }

        IsServersBusy = true;
        try
        {
            await _instanceServerListService.SaveServersAsync(Instance, Servers.ToList());
            _serversLoaded = true;
            ServersStatusMessage = $"Saved {Servers.Count} servers.";
        }
        catch (Exception exception)
        {
            ServersStatusMessage = $"Could not save servers: {exception.Message}";
            ReportError(ServersStatusMessage);
        }
        finally
        {
            IsServersBusy = false;
        }
    }

    private async Task LoadScreenshotsAsync()
    {
        if (Instance is null)
        {
            return;
        }

        IsScreenshotsBusy = true;
        ScreenshotsStatusMessage = "Listing screenshots...";
        var cancellationToken = DetailCancellationToken;
        try
        {
            var items = await _instanceScreenshotService.GetScreenshotsAsync(Instance, cancellationToken);
            Screenshots.Clear();
            foreach (var item in items)
            {
                var tile = new ScreenshotItemViewModel(item);
                Screenshots.Add(tile);
                _ = LoadScreenshotThumbnailAsync(tile, cancellationToken);
            }

            _screenshotsLoaded = true;
            ScreenshotsStatusMessage = Screenshots.Count == 0
                ? "No screenshots yet. Press F2 in-game to capture."
                : $"{Screenshots.Count} screenshots";
            OnPropertyChanged(nameof(ShowEmptyScreenshots));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            ScreenshotsStatusMessage = $"Could not list screenshots: {exception.Message}";
            ReportError(ScreenshotsStatusMessage);
        }
        finally
        {
            IsScreenshotsBusy = false;
            OnPropertyChanged(nameof(ShowEmptyScreenshots));
        }
    }

    private async Task LoadScreenshotThumbnailAsync(
        ScreenshotItemViewModel tile,
        CancellationToken cancellationToken)
    {
        try
        {
            var bitmap = await _instanceScreenshotService.GetThumbnailAsync(tile.Screenshot, cancellationToken);
            if (bitmap is null)
            {
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() => tile.Thumbnail = bitmap);
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            // Thumbnails are optional.
        }
    }

    private async Task LoadServersAsync()
    {
        if (Instance is null)
        {
            return;
        }

        IsServersBusy = true;
        ServersStatusMessage = "Loading servers...";
        var cancellationToken = DetailCancellationToken;
        try
        {
            var items = await _instanceServerListService.GetServersAsync(Instance, cancellationToken);
            Servers.Clear();
            foreach (var item in items)
            {
                Servers.Add(item);
            }

            _serversLoaded = true;
            ServersStatusMessage = Servers.Count == 0
                ? "No servers saved for this instance yet."
                : $"{Servers.Count} servers";
            OnPropertyChanged(nameof(ShowEmptyServers));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            ServersStatusMessage = $"Could not load servers: {exception.Message}";
            ReportError(ServersStatusMessage);
        }
        finally
        {
            IsServersBusy = false;
            OnPropertyChanged(nameof(ShowEmptyServers));
        }
    }

    private void ApplyContentFilter()
    {
        FilteredContentItems.Clear();
        var filter = ContentFilter.Trim();
        var items = SelectedContentCategory switch
        {
            InstanceContentCategory.Mods => Mods,
            InstanceContentCategory.ResourcePacks => ResourcePacks,
            InstanceContentCategory.ShaderPacks => ShaderPacks,
            InstanceContentCategory.Worlds => Worlds,
            _ => Mods
        };

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(filter)
                || item.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || item.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                FilteredContentItems.Add(item);
            }
        }

        OnPropertyChanged(nameof(ShowNoFilterMatches));
        OnPropertyChanged(nameof(ShowContentList));
        if (!_contentLoaded)
        {
            return;
        }

        var total = CurrentCategoryItemCount;
        var categoryLabel = ContentCategoryTitle.ToLowerInvariant();
        if (total == 0)
        {
            ContentStatusMessage = ContentEmptyMessage;
        }
        else if (!string.IsNullOrWhiteSpace(filter))
        {
            ContentStatusMessage = FilteredContentItems.Count == 0
                ? $"No {categoryLabel} match \"{filter}\"."
                : $"{FilteredContentItems.Count} of {total} {categoryLabel}";
        }
        else
        {
            ContentStatusMessage = $"{total} {categoryLabel}";
        }
    }

    private async Task<string> WriteOverviewDocumentAsync(string bodyHtml, string title)
    {
        var directory = Path.Combine(_appDataPaths.RootDirectory, "cache", "overview");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{_instanceId ?? "instance"}.html");
        var document = OverviewHtmlDocument.Wrap(bodyHtml, title);
        await File.WriteAllTextAsync(path, document);
        return path;
    }

    private static int ResolveCurseForgeProjectId(MinecraftInstance instance)
    {
        if (instance.CurseForgeProjectId > 0)
        {
            return instance.CurseForgeProjectId;
        }

        var folderName = Path.GetFileName(
            instance.GameDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var match = CurseForgeFolderIdRegex.Match(folderName);
        if (match.Success && int.TryParse(match.Groups["projectId"].Value, out var parsed) && parsed > 0)
        {
            return parsed;
        }

        return 0;
    }

    private Task<MinecraftInstance> CheckUpdatesForInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.CheckForUpdatesAsync(instance, cancellationToken)
            : _curseForgeService.CheckForUpdatesAsync(instance, cancellationToken);

    private Task<MinecraftInstance> InstallUpdateForInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.InstallUpdateAsync(instance, cancellationToken)
            : _curseForgeService.InstallUpdateAsync(instance, cancellationToken);

    private Task<MinecraftInstance> RepairForInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.RepairInstanceAsync(instance, cancellationToken)
            : _curseForgeService.RepairInstanceAsync(instance, cancellationToken);

    private void NotifyInstanceDerived()
    {
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(IsCurseForge));
        OnPropertyChanged(nameof(IsModrinth));
        OnPropertyChanged(nameof(IsManagedModpack));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CanInstallUpdate));
        OnPropertyChanged(nameof(CanRepair));
        OnPropertyChanged(nameof(VersionBadge));
        OnPropertyChanged(nameof(LoaderBadge));
        OnPropertyChanged(nameof(LastPlayedLabel));
        OnPropertyChanged(nameof(HasLastPlayed));
        OnPropertyChanged(nameof(PlayTimeLabel));
        OnPropertyChanged(nameof(HasPlayTime));
        CheckUpdatesCommand.NotifyCanExecuteChanged();
        InstallUpdateCommand.NotifyCanExecuteChanged();
        RepairCommand.NotifyCanExecuteChanged();
        if (Instance is not null)
        {
            PageTitle = Instance.Name;
        }
    }

    private void SubscribeToLaunchEvents()
    {
        if (_isSubscribedToLaunchEvents || _disposed)
        {
            return;
        }

        _launcherService.LaunchProcessExited += OnLaunchProcessExited;
        _isSubscribedToLaunchEvents = true;
    }

    private void UnsubscribeFromLaunchEvents()
    {
        if (!_isSubscribedToLaunchEvents)
        {
            return;
        }

        _launcherService.LaunchProcessExited -= OnLaunchProcessExited;
        _isSubscribedToLaunchEvents = false;
    }

    private async Task RefreshInstanceAfterPlayAsync(string instanceId)
    {
        try
        {
            var instances = await _instanceService.GetInstancesAsync();
            var refreshed = instances.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, instanceId, StringComparison.OrdinalIgnoreCase));
            if (refreshed is not null)
            {
                Instance = refreshed;
            }
        }
        catch
        {
            // Playtime UI refresh is best-effort.
        }
    }

    private void OnLaunchProcessExited(object? sender, LaunchProcessResult result)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (_disposed || Instance?.Id != result.InstanceId)
            {
                return;
            }

            if (_restoreWindowOnGameExit)
            {
                _restoreWindowOnGameExit = false;
                _launcherWindowService.Restore();
            }

            CrashLogPath = result.LogPath;
            await RefreshInstanceAfterPlayAsync(result.InstanceId);

            if (result.ExitCode == 0)
            {
                HasCrashReport = false;
                var playLabel = result.Duration >= PlayTimeFormatter.MinimumRecordedSession
                    ? $" · session {PlayTimeFormatter.Format((long)Math.Ceiling(result.Duration.TotalSeconds))}"
                    : string.Empty;
                StatusMessage = $"{result.InstanceName} closed{playLabel}.";
                return;
            }

            CrashTitle = $"{result.InstanceName} crashed.";
            CrashMessage = $"Minecraft exited with code {result.ExitCode}.";
            try
            {
                var likelyError = await _launchLogService.ReadLikelyErrorAsync(Instance, 80);
                if (!string.IsNullOrWhiteSpace(likelyError))
                {
                    CrashMessage = likelyError.Length > 600
                        ? likelyError[..600].TrimEnd() + "…"
                        : likelyError.Trim();
                }
            }
            catch
            {
                // Keep the exit-code fallback message.
            }

            HasCrashReport = true;
            StatusMessage = $"{result.InstanceName} crashed.";
        });
    }

    private CancellationToken DetailCancellationToken =>
        _detailCancellationSource?.Token ?? CancellationToken.None;

    private void ResetDetailCancellation()
    {
        _detailCancellationSource?.Cancel();
        _detailCancellationSource?.Dispose();
        _detailCancellationSource = new CancellationTokenSource();
    }

    private CancellationToken BeginMaintenance()
    {
        _maintenanceCancellationSource?.Dispose();
        _maintenanceCancellationSource = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        return _maintenanceCancellationSource.Token;
    }

    private void EndMaintenance()
    {
        _maintenanceCancellationSource?.Dispose();
        _maintenanceCancellationSource = null;
        if (_disposed)
        {
            return;
        }

        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
    }

    private static void OpenPath(string path)
    {
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo("explorer", $"\"{path}\"") { UseShellExecute = true });
            return;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", path);
            return;
        }

        Process.Start("xdg-open", path);
    }
}
