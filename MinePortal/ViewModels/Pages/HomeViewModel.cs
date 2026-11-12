using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public sealed partial class HomeViewModel : PageViewModelBase, IInitializableViewModel, IDisposable
{
    private readonly IInstanceService _instanceService;
    private readonly Lazy<ILauncherService> _launcherService;
    private readonly ISettingsService _settingsService;
    private readonly IAuthenticationService _authenticationService;
    private readonly INavigationService _navigationService;
    private readonly ILaunchLogService _launchLogService;
    private readonly Lazy<IJavaRuntimeInstaller> _javaRuntimeInstaller;
    private readonly Lazy<IInstanceImportExportService> _importExportService;
    private readonly IFilePickerService _filePickerService;
    private readonly Lazy<ICurseForgeService> _curseForgeService;
    private readonly Lazy<IModrinthService> _modrinthService;
    private readonly Lazy<IModLoaderPreparationService> _modLoaderPreparationService;
    private readonly IConfirmationDialogService _confirmationDialogService;
    private readonly IRemoteImageService _remoteImageService;
    private readonly IInstanceIconCacheService _iconCacheService;
    private readonly ILauncherWindowService _launcherWindowService;
    private bool _isSubscribedToAccount;
    private bool _isSubscribedToLaunchEvents;
    private bool _suppressHomeSortPersist;
    private bool _iconBackfillStarted;
    private bool _restoreWindowOnGameExit;
    private bool _disposed;
    private CancellationTokenSource? _maintenanceCancellationSource;
    private MinecraftInstance? _diagnosticsInstance;

    [ObservableProperty]
    private string _statusMessage = LocalizationLoader.Get("Home.Ready", "Ready");

    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private PackTileViewModel? _selectedTile;

    [ObservableProperty]
    private bool _hasCrashReport;

    [ObservableProperty]
    private string _crashTitle = LocalizationLoader.Get("Home.CrashTitleDefault", "Minecraft closed unexpectedly.");

    [ObservableProperty]
    private string _crashMessage = LocalizationLoader.Get("Home.CrashMessageDefault", "Open the launch log or copy the likely error section for troubleshooting.");

    [ObservableProperty]
    private string _crashLogPath = LocalizationLoader.Get("Home.NoLaunchLog", "No launch log yet.");

    [ObservableProperty]
    private bool _canInstallCompatibleJava;

    [ObservableProperty]
    private string? _compatibleJavaVersionId;

    [ObservableProperty]
    private string _selectedHomeSortMode = "LastPlayed";

    public HomeViewModel(
        IInstanceService instanceService,
        Lazy<ILauncherService> launcherService,
        ISettingsService settingsService,
        IAuthenticationService authenticationService,
        INavigationService navigationService,
        ILaunchLogService launchLogService,
        Lazy<IJavaRuntimeInstaller> javaRuntimeInstaller,
        Lazy<IInstanceImportExportService> importExportService,
        IFilePickerService filePickerService,
        Lazy<ICurseForgeService> curseForgeService,
        Lazy<IModrinthService> modrinthService,
        Lazy<IModLoaderPreparationService> modLoaderPreparationService,
        IConfirmationDialogService confirmationDialogService,
        IRemoteImageService remoteImageService,
        IInstanceIconCacheService iconCacheService,
        ILauncherWindowService launcherWindowService)
        : base("Home")
    {
        _instanceService = instanceService;
        _launcherService = launcherService;
        _settingsService = settingsService;
        _authenticationService = authenticationService;
        _navigationService = navigationService;
        _launchLogService = launchLogService;
        _javaRuntimeInstaller = javaRuntimeInstaller;
        _importExportService = importExportService;
        _filePickerService = filePickerService;
        _curseForgeService = curseForgeService;
        _modrinthService = modrinthService;
        _modLoaderPreparationService = modLoaderPreparationService;
        _confirmationDialogService = confirmationDialogService;
        _remoteImageService = remoteImageService;
        _iconCacheService = iconCacheService;
        _launcherWindowService = launcherWindowService;
        LocalizationLoader.LanguageChanged += OnLanguageChanged;
        RefreshLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedChrome();

    private void RefreshLocalizedChrome()
    {
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(AccountDetail));
        OnPropertyChanged(nameof(InstanceCountLabel));
        OnPropertyChanged(nameof(ExportButtonLabel));
        OnPropertyChanged(nameof(ExportButtonTooltip));
        OnPropertyChanged(nameof(InstallAllUpdatesLabel));
        OnPropertyChanged(nameof(ShowStatusMessage));
    }

    public string? PendingSelectedInstanceId { get; set; }

    public ObservableCollection<PackTileViewModel> InstanceTiles { get; } = [];

    public ObservableCollection<string> HomeSortModes { get; } =
        ["LastPlayed", "MostPlayed", "Name", "PinnedFirst", "Manual"];

    public bool HasInstances => InstanceTiles.Count > 0;

    public bool ShowEmptyInstances => !IsLoading && !HasInstances;

    public string AccountDisplayName => CurrentAccount?.Username
        ?? LocalizationLoader.Get("Accounts.NotSignedIn", "Not signed in");

    public string AccountDetail => CurrentAccount?.Email
        ?? LocalizationLoader.Get("Accounts.SignInHint", "Sign in with Microsoft to launch online.");

    public bool IsAccountSignedIn => CurrentAccount is not null;

    public string InstanceCountLabel => InstanceTiles.Count == 1
        ? LocalizationLoader.Get("Home.InstanceCountOne", "1 instance")
        : LocalizationLoader.Format("Home.InstanceCountFormat", "{0} instances", InstanceTiles.Count);

    public bool CanExportSelected => SelectedTile is not null && !IsBusy;

    public string ExportButtonLabel => SelectedTile is null
        ? LocalizationLoader.Get("Home.Export", "Export")
        : LocalizationLoader.Format("Home.ExportWithName", "Export · {0}", TruncateLabel(SelectedTile.Name, 18));

    public string ExportButtonTooltip => SelectedTile is null
        ? LocalizationLoader.Get("Home.ExportSelectFirst", "Select a pack card first, then export it")
        : LocalizationLoader.Format("Home.ExportNamed", "Export {0}", SelectedTile.Name);

    public bool ShowStatusMessage =>
        IsBusy
        || IsLoading
        || (!string.Equals(StatusMessage, LocalizationLoader.Get("Home.Ready", "Ready"), StringComparison.Ordinal)
            && !StatusMessage.StartsWith(
                LocalizationLoader.Get("Home.CreateInstanceHint", "Create an instance to get started."),
                StringComparison.OrdinalIgnoreCase));

    public bool CanCancelMaintenance => IsBusy
                                        && _maintenanceCancellationSource is { IsCancellationRequested: false };

    public bool CanCheckAllUpdates =>
        !IsBusy && InstanceTiles.Any(tile => tile.CanCheckUpdates);

    public bool CanInstallAllUpdates =>
        !IsBusy && InstanceTiles.Any(tile => tile.CanInstallUpdate);

    public string InstallAllUpdatesLabel
    {
        get
        {
            var count = InstanceTiles.Count(tile => tile.CanInstallUpdate);
            return count <= 0
                ? LocalizationLoader.Get("Home.InstallAllUpdates", "Install updates")
                : LocalizationLoader.Format("Home.InstallAllUpdatesCount", "Install updates ({0})", count);
        }
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            if (!_isSubscribedToAccount)
            {
                _authenticationService.CurrentAccountChanged += OnAccountChanged;
                _isSubscribedToAccount = true;
            }

            // Sync immediately — restore may have finished before this view subscribed.
            CurrentAccount = _authenticationService.CurrentAccount;

            // Local instance list first — do not construct CmlLib / marketplace services yet.
            var selectedInstanceId = PendingSelectedInstanceId;
            PendingSelectedInstanceId = null;
            await RefreshInstancesAsync(selectedInstanceId);
            StatusMessage = HasInstances
                ? LocalizationLoader.Get("Home.Ready", "Ready")
                : LocalizationLoader.Get("Home.CreateInstanceHint", "Create an instance to get started.");
        }
        finally
        {
            IsLoading = false;
            NotifyHomeState();
        }

        // Heavy services after first usable desk paint.
        Dispatcher.UIThread.Post(SubscribeToLaunchEvents, DispatcherPriority.Background);
        _ = BackfillMissingIconsAsync();
    }

    [RelayCommand]
    private void CreateInstance()
    {
        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForCreate());
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        try
        {
            StatusMessage = "Starting Microsoft login...";
            CurrentAccount = await _authenticationService.LoginWithMicrosoftAsync();
            StatusMessage = $"Signed in as {CurrentAccount.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Microsoft login failed: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private void GoToAccounts()
    {
        _navigationService.NavigateTo<AccountsViewModel>();
    }

    [RelayCommand]
    private void GoToDiscover()
    {
        _navigationService.NavigateTo<ModpacksViewModel>();
    }

    [RelayCommand]
    private void OpenDownloads()
    {
        _navigationService.NavigateTo<DownloadsViewModel>();
    }

    [RelayCommand(CanExecute = nameof(CanRunManageAction))]
    private async Task ImportAsync()
    {
        try
        {
            var archivePath = await _filePickerService.PickOpenFileAsync(
                "Import MinePortal or Minecraft game zip",
                [
                    new FilePickerTypeFilter("MinePortal instance", ["*.mineportal.zip"]),
                    new FilePickerTypeFilter("Minecraft game zip", ["*.zip"])
                ]);
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                return;
            }

            ClearError();
            IsBusy = true;
            StatusMessage = "Importing archive...";
            var imported = await _importExportService.Value.ImportAsync(archivePath);
            StatusMessage = imported.MinecraftVersion.Equals("unknown", StringComparison.OrdinalIgnoreCase)
                ? $"Imported {imported.Name} as a plain game folder. Set the Minecraft version in settings before launching."
                : $"Imported {imported.Name}.";
            await RefreshInstancesAsync(imported.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Import failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunManageAction))]
    private async Task ImportPrismFolderAsync()
    {
        try
        {
            var folderPath = await _filePickerService.PickFolderAsync("Import Prism/MultiMC instance folder");
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return;
            }

            ClearError();
            IsBusy = true;
            StatusMessage = "Importing Prism/MultiMC instance...";
            var imported = await _importExportService.Value.ImportFromPrismFolderAsync(folderPath);
            StatusMessage = $"Imported {imported.Name}.";
            await RefreshInstancesAsync(imported.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Prism/MultiMC import failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunManageAction))]
    private async Task ImportPrismInstancesRootAsync()
    {
        try
        {
            var folderPath = await _filePickerService.PickFolderAsync(
                "Import Prism/MultiMC instances folder (or launcher root)");
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return;
            }

            ClearError();
            IsBusy = true;
            StatusMessage = "Importing Prism/MultiMC instances...";
            var imported = await _importExportService.Value.ImportFromPrismInstancesRootAsync(folderPath);
            StatusMessage = imported.Count == 1
                ? $"Imported {imported[0].Name}."
                : $"Imported {imported.Count} Prism/MultiMC instances.";
            await RefreshInstancesAsync(imported.LastOrDefault()?.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Prism/MultiMC bulk import failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportSelected))]
    private async Task ExportAsync()
    {
        if (SelectedTile is null)
        {
            return;
        }

        var instance = SelectedTile.Instance;
        try
        {
            var safeName = string.Concat(instance.Name.Select(ch =>
                Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            var destinationPath = await _filePickerService.PickSaveFileAsync(
                "Export MinePortal instance",
                [new FilePickerTypeFilter("MinePortal instance", ["*.mineportal.zip"])],
                $"{safeName}.mineportal.zip");
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                return;
            }

            if (!destinationPath.EndsWith(".mineportal.zip", StringComparison.OrdinalIgnoreCase)
                && !destinationPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                destinationPath += ".mineportal.zip";
            }

            ClearError();
            IsBusy = true;
            StatusMessage = $"Exporting {instance.Name}...";
            await _importExportService.Value.ExportAsync(instance, destinationPath);
            StatusMessage = $"Exported {instance.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Export failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportSelected))]
    private async Task ExportPlainGameFilesAsync()
    {
        if (SelectedTile is null)
        {
            return;
        }

        var instance = SelectedTile.Instance;
        try
        {
            var safeName = string.Concat(instance.Name.Select(ch =>
                Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
            var destinationPath = await _filePickerService.PickSaveFileAsync(
                "Export Minecraft game files",
                [new FilePickerTypeFilter("Zip archive", ["*.zip"])],
                $"{safeName}-game.zip");
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                return;
            }

            if (!destinationPath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                destinationPath += ".zip";
            }

            ClearError();
            IsBusy = true;
            StatusMessage = $"Exporting game files for {instance.Name}...";
            await _importExportService.Value.ExportPlainGameDirectoryAsync(instance, destinationPath);
            StatusMessage = $"Exported game files for {instance.Name}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Export failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExportSelected))]
    private async Task ExportPrismFolderAsync()
    {
        if (SelectedTile is null)
        {
            return;
        }

        var instance = SelectedTile.Instance;
        try
        {
            var folderPath = await _filePickerService.PickFolderAsync("Export Prism/MultiMC instance folder");
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return;
            }

            ClearError();
            IsBusy = true;
            StatusMessage = $"Exporting {instance.Name} to Prism/MultiMC folder...";
            await _importExportService.Value.ExportToPrismFolderAsync(instance, folderPath);
            StatusMessage = $"Exported {instance.Name} to Prism/MultiMC folder.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Prism/MultiMC export failed: {exception.Message}";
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
            await _javaRuntimeInstaller.Value.InstallRuntimeForVersionAsync(CompatibleJavaVersionId);
            CanInstallCompatibleJava = false;
            StatusMessage = $"Java runtime for Minecraft {CompatibleJavaVersionId} installed. Try launching again.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Java install failed: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanShowDiagnosticsActions))]
    private async Task OpenLatestLogAsync()
    {
        if (_diagnosticsInstance is null)
        {
            return;
        }

        try
        {
            await _launchLogService.OpenLatestLogAsync(_diagnosticsInstance);
            StatusMessage = $"Opened latest launch log for {_diagnosticsInstance.Name}.";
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
        if (_diagnosticsInstance is null)
        {
            return;
        }

        try
        {
            var text = await _launchLogService.ReadLikelyErrorAsync(_diagnosticsInstance, 80);
            if (string.IsNullOrWhiteSpace(text))
            {
                StatusMessage = $"No launch log exists for {_diagnosticsInstance.Name}.";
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
        if (_maintenanceCancellationSource is not { IsCancellationRequested: false } cancellationSource)
        {
            return;
        }

        StatusMessage = "Cancelling operation...";
        cancellationSource.Cancel();
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
    }

    private bool CanRunManageAction() => !IsBusy;

    private bool CanInstallCompatibleJavaRuntime() => CanInstallCompatibleJava;

    private bool CanShowDiagnosticsActions() => _diagnosticsInstance is not null;

    partial void OnCanInstallCompatibleJavaChanged(bool value) =>
        InstallCompatibleJavaCommand.NotifyCanExecuteChanged();

    partial void OnSelectedTileChanged(PackTileViewModel? value)
    {
        foreach (var tile in InstanceTiles)
        {
            tile.IsSelected = ReferenceEquals(tile, value);
        }

        OnPropertyChanged(nameof(CanExportSelected));
        OnPropertyChanged(nameof(ExportButtonLabel));
        OnPropertyChanged(nameof(ExportButtonTooltip));
        ExportCommand.NotifyCanExecuteChanged();
        ExportPlainGameFilesCommand.NotifyCanExecuteChanged();
        ExportPrismFolderCommand.NotifyCanExecuteChanged();
        OpenSelectedDetailsCommand.NotifyCanExecuteChanged();
    }

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(ShowStatusMessage));

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(AccountDetail));
        OnPropertyChanged(nameof(IsAccountSignedIn));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyInstances));
        OnPropertyChanged(nameof(ShowStatusMessage));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCancelMaintenance));
        OnPropertyChanged(nameof(CanExportSelected));
        OnPropertyChanged(nameof(ShowStatusMessage));
        ImportCommand.NotifyCanExecuteChanged();
        ImportPrismFolderCommand.NotifyCanExecuteChanged();
        ImportPrismInstancesRootCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
        ExportPlainGameFilesCommand.NotifyCanExecuteChanged();
        ExportPrismFolderCommand.NotifyCanExecuteChanged();
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCheckAllUpdates));
        CheckAllUpdatesCommand.NotifyCanExecuteChanged();
        NotifyBulkUpdateCommands();
    }

    private void NotifyBulkUpdateCommands()
    {
        OnPropertyChanged(nameof(CanInstallAllUpdates));
        OnPropertyChanged(nameof(InstallAllUpdatesLabel));
        InstallAllUpdatesCommand.NotifyCanExecuteChanged();
    }

    private async Task RefreshInstancesAsync(string? selectedInstanceId = null)
    {
        var instances = await _instanceService.GetInstancesAsync();
        var settings = await _settingsService.LoadAsync();
        _suppressHomeSortPersist = true;
        try
        {
            SelectedHomeSortMode = NormalizeHomeSortMode(settings.HomeSortMode);
        }
        finally
        {
            _suppressHomeSortPersist = false;
        }

        var pinned = new HashSet<string>(
            settings.PinnedInstanceIds ?? [],
            StringComparer.OrdinalIgnoreCase);
        var previousSelectedId = selectedInstanceId ?? SelectedTile?.Instance.Id;

        InstanceTiles.Clear();
        const int immediateArtworkBudget = 8;
        var index = 0;
        foreach (var instance in SortInstances(instances, settings, pinned))
        {
            var tile = CreateTile(instance, pinned.Contains(instance.Id));
            InstanceTiles.Add(tile);
            if (index < immediateArtworkBudget
                || string.Equals(instance.Id, previousSelectedId, StringComparison.OrdinalIgnoreCase))
            {
                _ = tile.LoadArtworkAsync();
            }

            index++;
        }

        SelectedTile = !string.IsNullOrWhiteSpace(previousSelectedId)
            ? InstanceTiles.FirstOrDefault(tile => tile.Instance.Id == previousSelectedId) ?? InstanceTiles.FirstOrDefault()
            : InstanceTiles.FirstOrDefault();

        if (SelectedTile is not null)
        {
            _ = SelectedTile.LoadArtworkAsync();
        }

        NotifyHomeState();
    }

    private PackTileViewModel CreateTile(MinecraftInstance instance, bool isPinned) =>
        new(
            instance,
            _remoteImageService,
            LaunchInstanceAsync,
            OpenInstanceFolderAsync,
            OpenInstanceSettingsAsync,
            CheckUpdatesAsync,
            InstallUpdateAsync,
            RepairInstanceAsync,
            DeleteInstanceAsync,
            SelectTile,
            OpenDetailsForTile,
            TogglePinAsync,
            isPinned);

    private static string NormalizeHomeSortMode(string? mode) =>
        mode switch
        {
            "Name" => "Name",
            "PinnedFirst" => "PinnedFirst",
            "Manual" => "Manual",
            "MostPlayed" => "MostPlayed",
            _ => "LastPlayed"
        };

    private static IEnumerable<MinecraftInstance> SortInstances(
        IReadOnlyList<MinecraftInstance> instances,
        LauncherSettings settings,
        IReadOnlySet<string> pinned)
    {
        var mode = NormalizeHomeSortMode(settings.HomeSortMode);
        if (mode == "Manual" || (settings.InstanceSortOrder?.Count > 0 && mode == "Manual"))
        {
            return OrderByManualSort(instances, settings.InstanceSortOrder ?? []);
        }

        return mode switch
        {
            "Name" => instances
                .OrderByDescending(instance => pinned.Contains(instance.Id))
                .ThenBy(instance => instance.Name, StringComparer.OrdinalIgnoreCase),
            "PinnedFirst" => instances
                .OrderByDescending(instance => pinned.Contains(instance.Id))
                .ThenByDescending(instance => instance.LastPlayed ?? DateTimeOffset.MinValue)
                .ThenBy(instance => instance.Name, StringComparer.OrdinalIgnoreCase),
            "MostPlayed" => instances
                .OrderByDescending(instance => pinned.Contains(instance.Id))
                .ThenByDescending(instance => instance.TotalPlayTimeSeconds)
                .ThenByDescending(instance => instance.LastPlayed ?? DateTimeOffset.MinValue)
                .ThenBy(instance => instance.Name, StringComparer.OrdinalIgnoreCase),
            _ => instances
                .OrderByDescending(instance => pinned.Contains(instance.Id))
                .ThenByDescending(instance => instance.LastPlayed ?? DateTimeOffset.MinValue)
                .ThenBy(instance => instance.Name, StringComparer.OrdinalIgnoreCase)
        };
    }

    private static IEnumerable<MinecraftInstance> OrderByManualSort(
        IReadOnlyList<MinecraftInstance> instances,
        IReadOnlyList<string> sortOrder)
    {
        var byId = instances.ToDictionary(instance => instance.Id, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in sortOrder)
        {
            if (byId.TryGetValue(id, out var instance) && seen.Add(instance.Id))
            {
                yield return instance;
            }
        }

        foreach (var instance in instances.OrderBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (seen.Add(instance.Id))
            {
                yield return instance;
            }
        }
    }

    [RelayCommand]
    private async Task MoveTileEarlierAsync(PackTileViewModel? tile)
    {
        if (tile is null)
        {
            return;
        }

        await ReorderTileAsync(tile, delta: -1);
    }

    [RelayCommand]
    private async Task MoveTileLaterAsync(PackTileViewModel? tile)
    {
        if (tile is null)
        {
            return;
        }

        await ReorderTileAsync(tile, delta: 1);
    }

    private Task ReorderTileAsync(PackTileViewModel tile, int delta)
    {
        var index = InstanceTiles.IndexOf(tile);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= InstanceTiles.Count)
        {
            return Task.CompletedTask;
        }

        return MoveTileToIndexAsync(tile, target);
    }

    public async Task MoveTileToIndexAsync(PackTileViewModel tile, int targetIndex)
    {
        var index = InstanceTiles.IndexOf(tile);
        if (index < 0 || targetIndex < 0 || targetIndex >= InstanceTiles.Count || index == targetIndex)
        {
            return;
        }

        InstanceTiles.Move(index, targetIndex);
        try
        {
            var settings = await _settingsService.LoadAsync();
            settings.HomeSortMode = "Manual";
            settings.InstanceSortOrder = InstanceTiles.Select(candidate => candidate.Instance.Id).ToList();
            await _settingsService.SaveAsync(settings);
            _suppressHomeSortPersist = true;
            SelectedHomeSortMode = "Manual";
            _suppressHomeSortPersist = false;
            StatusMessage = "Pack order updated.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not save pack order: {exception.Message}";
            ReportError(StatusMessage);
            await RefreshInstancesAsync(tile.Instance.Id);
        }
    }

    private async Task TogglePinAsync(PackTileViewModel tile)
    {
        try
        {
            var settings = await _settingsService.LoadAsync();
            settings.PinnedInstanceIds ??= [];
            if (settings.PinnedInstanceIds.Contains(tile.Instance.Id, StringComparer.OrdinalIgnoreCase))
            {
                settings.PinnedInstanceIds.RemoveAll(id =>
                    string.Equals(id, tile.Instance.Id, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                settings.PinnedInstanceIds.Add(tile.Instance.Id);
            }

            await _settingsService.SaveAsync(settings);
            await RefreshInstancesAsync(tile.Instance.Id);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not update pin: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    partial void OnSelectedHomeSortModeChanged(string value)
    {
        if (_suppressHomeSortPersist)
        {
            return;
        }

        _ = PersistHomeSortModeAsync(value);
    }

    private async Task PersistHomeSortModeAsync(string mode)
    {
        try
        {
            var settings = await _settingsService.LoadAsync();
            settings.HomeSortMode = NormalizeHomeSortMode(mode);
            await _settingsService.SaveAsync(settings);
            await RefreshInstancesAsync(SelectedTile?.Instance.Id);
        }
        catch
        {
            // Sort persistence is best-effort.
        }
    }

    private void SelectTile(PackTileViewModel tile)
    {
        SelectedTile = tile;
        _ = tile.LoadArtworkAsync();
    }

    private void OpenDetailsForTile(PackTileViewModel tile)
    {
        SelectedTile = tile;
        _navigationService.NavigateTo<InstanceDetailViewModel>(viewModel =>
            viewModel.OpenForInstance(tile.Instance.Id));
    }

    [RelayCommand(CanExecute = nameof(CanOpenSelectedDetails))]
    private void OpenSelectedDetails()
    {
        if (SelectedTile is null)
        {
            return;
        }

        OpenDetailsForTile(SelectedTile);
    }

    private bool CanOpenSelectedDetails() => SelectedTile is not null;

    private async Task LaunchInstanceAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        _diagnosticsInstance = tile.Instance;
        OpenLatestLogCommand.NotifyCanExecuteChanged();
        CopyLikelyErrorCommand.NotifyCanExecuteChanged();

        try
        {
            HasCrashReport = false;
            CanInstallCompatibleJava = false;
            CompatibleJavaVersionId = null;
            CrashLogPath = LocalizationLoader.Get("Home.NoLaunchLog", "No launch log yet.");
            StatusMessage = $"Launching {tile.Instance.Name}...";
            var settings = await _settingsService.LoadAsync();
            await _launcherService.Value.LaunchAsync(tile.Instance, settings);
            StatusMessage = $"{tile.Instance.Name} process started.";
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
            await RefreshCrashLogAsync(tile.Instance);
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

    private async Task OpenInstanceFolderAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        var settings = await _settingsService.LoadAsync();
        var path = string.IsNullOrWhiteSpace(tile.Instance.GameDirectory)
            ? settings.MinecraftDirectory
            : tile.Instance.GameDirectory;

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            StatusMessage = "Instance folder is not available yet.";
            return;
        }

        OpenPath(path);
        StatusMessage = $"Opened folder for {tile.Instance.Name}.";
    }

    private Task OpenInstanceSettingsAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForEdit(tile.Instance.Id));
        return Task.CompletedTask;
    }

    private async Task CheckUpdatesAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        ClearError();
        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        try
        {
            StatusMessage = $"Checking updates for {tile.Instance.Name}...";
            var updated = await CheckUpdatesForInstanceAsync(tile.Instance, cancellationToken);
            StatusMessage = updated.HasUpdate
                ? $"{updated.Name} has an available update."
                : $"{updated.Name} is up to date.";
            await RefreshInstancesAsync(updated.Id);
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
            EndMaintenanceOperation();
        }
    }

    [RelayCommand(CanExecute = nameof(CanCheckAllUpdates))]
    private async Task CheckAllUpdatesAsync()
    {
        var targets = InstanceTiles
            .Where(tile => tile.IsManagedModpack)
            .Select(tile => tile.Instance)
            .ToList();
        if (targets.Count == 0)
        {
            StatusMessage = "No managed modpacks to check.";
            return;
        }

        ClearError();
        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        var updatesFound = 0;
        var checkedCount = 0;
        string? focusId = SelectedTile?.Instance.Id;
        try
        {
            foreach (var instance in targets)
            {
                cancellationToken.ThrowIfCancellationRequested();
                checkedCount++;
                StatusMessage = $"Checking updates ({checkedCount}/{targets.Count}): {instance.Name}...";
                var updated = await CheckUpdatesForInstanceAsync(instance, cancellationToken);
                if (updated.HasUpdate)
                {
                    updatesFound++;
                }

                focusId = updated.Id;
                await RefreshInstancesAsync(focusId);
            }

            StatusMessage = updatesFound == 0
                ? $"All {targets.Count} packs are up to date."
                : $"{updatesFound} of {targets.Count} packs have updates.";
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
            EndMaintenanceOperation();
            CheckAllUpdatesCommand.NotifyCanExecuteChanged();
            NotifyBulkUpdateCommands();
        }
    }

    [RelayCommand(CanExecute = nameof(CanInstallAllUpdates))]
    private async Task InstallAllUpdatesAsync()
    {
        var targets = InstanceTiles
            .Where(tile => tile.CanInstallUpdate)
            .Select(tile => tile.Instance)
            .ToList();
        if (targets.Count == 0)
        {
            StatusMessage = "No packs are marked for update.";
            return;
        }

        var names = string.Join(
            Environment.NewLine,
            targets.Select(instance => $"• {instance.Name}"));
        try
        {
            var confirmed = await _confirmationDialogService.ConfirmActionAsync(
                "Install pack updates",
                $"Install updates for {targets.Count} pack{(targets.Count == 1 ? string.Empty : "s")}?",
                $"Each pack will download and apply its latest compatible update. Progress shows on Downloads.{Environment.NewLine}{Environment.NewLine}{names}",
                "Install all updates",
                destructive: false);
            if (!confirmed)
            {
                StatusMessage = "Bulk update cancelled.";
                return;
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not confirm bulk update: {exception.Message}";
            ReportError(StatusMessage);
            return;
        }

        ClearError();
        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        var installed = 0;
        var failed = 0;
        string? focusId = SelectedTile?.Instance.Id;
        try
        {
            for (var index = 0; index < targets.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var instance = targets[index];
                StatusMessage =
                    $"Installing updates ({index + 1}/{targets.Count}): {instance.Name}. Progress is available on Downloads.";
                try
                {
                    var updated = await InstallUpdateForInstanceAsync(instance, cancellationToken);
                    installed++;
                    focusId = updated.Id;
                    await RefreshInstancesAsync(updated.Id);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failed++;
                    ReportError($"{instance.Name}: {exception.Message}");
                    await RefreshInstancesAsync(instance.Id);
                }
            }

            StatusMessage = failed == 0
                ? $"Installed updates for {installed} pack{(installed == 1 ? string.Empty : "s")}."
                : $"Installed {installed} update{(installed == 1 ? string.Empty : "s")}; {failed} failed.";
            if (focusId is not null)
            {
                await RefreshInstancesAsync(focusId);
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Bulk update cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Bulk update failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsBusy = false;
            EndMaintenanceOperation();
            NotifyBulkUpdateCommands();
        }
    }

    private async Task InstallUpdateAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        ClearError();
        try
        {
            StatusMessage = $"Loading update details for {tile.Instance.Name}...";
            var preview = await GetUpdatePreviewForInstanceAsync(tile.Instance);
            if (preview is null)
            {
                StatusMessage = $"{tile.Instance.Name} is already up to date.";
                await RefreshInstancesAsync(tile.Instance.Id);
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

        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        try
        {
            StatusMessage = $"Installing update for {tile.Instance.Name}. Progress is available on Downloads.";
            var updated = await InstallUpdateForInstanceAsync(tile.Instance, cancellationToken);
            StatusMessage = updated.Type == InstanceType.Modrinth
                ? $"{updated.Name} updated to Modrinth version {updated.ModrinthVersionId}."
                : $"{updated.Name} updated to CurseForge file {updated.CurseForgeFileId}.";
            await RefreshInstancesAsync(updated.Id);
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
            EndMaintenanceOperation();
        }
    }

    private async Task RepairInstanceAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        ClearError();
        var cancellationToken = BeginMaintenanceOperation();
        IsBusy = true;
        try
        {
            StatusMessage = $"Repairing {tile.Instance.Name}. Progress is available on Downloads.";
            var repaired = await RepairForInstanceAsync(tile.Instance, cancellationToken);
            var settings = await _settingsService.LoadAsync(cancellationToken);
            await _modLoaderPreparationService.Value.PrepareModLoaderAsync(repaired, settings, cancellationToken);
            StatusMessage = $"{repaired.Name} repair completed. Loader artifacts are ready.";
            await RefreshInstancesAsync(repaired.Id);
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
            EndMaintenanceOperation();
        }
    }

    private async Task DeleteInstanceAsync(PackTileViewModel tile)
    {
        SelectedTile = tile;
        var deletedName = tile.Instance.Name;

        try
        {
            if (!await _confirmationDialogService.ConfirmInstanceDeletionAsync(deletedName))
            {
                return;
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not confirm deletion: {exception.Message}";
            ReportError(StatusMessage);
            return;
        }

        ClearError();
        IsBusy = true;
        try
        {
            await _instanceService.DeleteInstanceAsync(tile.Instance.Id);
            StatusMessage = $"Deleted {deletedName} and its managed files.";
            await RefreshInstancesAsync();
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

    private Task<MinecraftInstance> CheckUpdatesForInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.Value.CheckForUpdatesAsync(instance, cancellationToken)
            : _curseForgeService.Value.CheckForUpdatesAsync(instance, cancellationToken);

    private Task<PackUpdatePreview?> GetUpdatePreviewForInstanceAsync(MinecraftInstance instance) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.Value.GetUpdatePreviewAsync(instance)
            : _curseForgeService.Value.GetUpdatePreviewAsync(instance);

    private Task<MinecraftInstance> InstallUpdateForInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.Value.InstallUpdateAsync(instance, cancellationToken)
            : _curseForgeService.Value.InstallUpdateAsync(instance, cancellationToken);

    private Task<MinecraftInstance> RepairForInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken) =>
        instance.Type == InstanceType.Modrinth
            ? _modrinthService.Value.RepairInstanceAsync(instance, cancellationToken)
            : _curseForgeService.Value.RepairInstanceAsync(instance, cancellationToken);

    private void SubscribeToLaunchEvents()
    {
        if (_isSubscribedToLaunchEvents || _disposed)
        {
            return;
        }

        _launcherService.Value.LaunchProcessExited += OnLaunchProcessExited;
        _isSubscribedToLaunchEvents = true;
    }

    private void OnLaunchProcessExited(object? sender, LaunchProcessResult result)
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (_disposed || _diagnosticsInstance?.Id != result.InstanceId)
            {
                return;
            }

            if (_restoreWindowOnGameExit)
            {
                _restoreWindowOnGameExit = false;
                _launcherWindowService.Restore();
            }

            CrashLogPath = result.LogPath;
            try
            {
                await RefreshInstancesAsync(result.InstanceId);
            }
            catch
            {
                // Library refresh is best-effort after exit.
            }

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
                var likelyError = await _launchLogService.ReadLikelyErrorAsync(_diagnosticsInstance, 80);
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

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        LocalizationLoader.LanguageChanged -= OnLanguageChanged;
        if (_isSubscribedToLaunchEvents)
        {
            _launcherService.Value.LaunchProcessExited -= OnLaunchProcessExited;
            _isSubscribedToLaunchEvents = false;
        }

        if (_isSubscribedToAccount)
        {
            _authenticationService.CurrentAccountChanged -= OnAccountChanged;
            _isSubscribedToAccount = false;
        }

        // Do not cancel in-flight repair/update work when leaving Home.
        // Progress stays on Downloads; cancel from there or via Cancel on Home.
        // EndMaintenanceOperation disposes the CTS when the task finishes.
    }

    private async Task RefreshCrashLogAsync(MinecraftInstance instance)
    {
        var log = await _launchLogService.GetLatestLogAsync(instance);
        CrashLogPath = log?.Path ?? LocalizationLoader.Get("Home.NoLaunchLog", "No launch log yet.");
    }

    private CancellationToken BeginMaintenanceOperation()
    {
        _maintenanceCancellationSource?.Dispose();
        _maintenanceCancellationSource = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanCancelMaintenance));
        CancelMaintenanceCommand.NotifyCanExecuteChanged();
        return _maintenanceCancellationSource.Token;
    }

    private void EndMaintenanceOperation()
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

    private void OnAccountChanged(object? sender, Account? account)
    {
        Dispatcher.UIThread.Post(() => CurrentAccount = account);
    }

    private void NotifyHomeState()
    {
        OnPropertyChanged(nameof(HasInstances));
        OnPropertyChanged(nameof(ShowEmptyInstances));
        OnPropertyChanged(nameof(InstanceCountLabel));
        OnPropertyChanged(nameof(CanExportSelected));
        OnPropertyChanged(nameof(ExportButtonLabel));
        OnPropertyChanged(nameof(ExportButtonTooltip));
        OnPropertyChanged(nameof(ShowStatusMessage));
        OnPropertyChanged(nameof(CanCheckAllUpdates));
        ExportCommand.NotifyCanExecuteChanged();
        ExportPlainGameFilesCommand.NotifyCanExecuteChanged();
        ExportPrismFolderCommand.NotifyCanExecuteChanged();
        CheckAllUpdatesCommand.NotifyCanExecuteChanged();
        NotifyBulkUpdateCommands();
    }

    private async Task BackfillMissingIconsAsync()
    {
        if (_iconBackfillStarted)
        {
            return;
        }

        _iconBackfillStarted = true;

        // Let first paint + instance artwork settle before network icon repair.
        await Task.Delay(1500);

        var needsBackfill = InstanceTiles
            .Where(tile =>
                (string.IsNullOrWhiteSpace(tile.Instance.IconPath)
                 || string.IsNullOrWhiteSpace(tile.Instance.IconUrl))
                && (tile.Instance.CurseForgeProjectId > 0
                    || !string.IsNullOrWhiteSpace(tile.Instance.ModrinthProjectId)))
            .ToList();

        foreach (var tile in needsBackfill)
        {
            try
            {
                var iconUrl = tile.Instance.IconUrl;
                if (string.IsNullOrWhiteSpace(iconUrl))
                {
                    if (tile.Instance.CurseForgeProjectId > 0)
                    {
                        iconUrl = await _curseForgeService.Value.GetProjectIconUrlAsync(tile.Instance.CurseForgeProjectId);
                    }
                    else if (!string.IsNullOrWhiteSpace(tile.Instance.ModrinthProjectId))
                    {
                        iconUrl = await _modrinthService.Value.GetProjectIconUrlAsync(tile.Instance.ModrinthProjectId);
                    }
                }

                if (string.IsNullOrWhiteSpace(iconUrl))
                {
                    continue;
                }

                var iconPath = tile.Instance.IconPath;
                if (string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath))
                {
                    iconPath = await _iconCacheService.EnsureCachedAsync(tile.Instance.Id, iconUrl);
                }

                var updated = await _instanceService.SetInstanceIconAsync(tile.Instance.Id, iconUrl, iconPath);
                var index = InstanceTiles.IndexOf(tile);
                if (index < 0)
                {
                    continue;
                }

                var wasSelected = ReferenceEquals(SelectedTile, tile);
                var refreshed = CreateTile(updated, tile.IsPinned);
                InstanceTiles[index] = refreshed;
                if (wasSelected)
                {
                    SelectedTile = refreshed;
                }

                _ = refreshed.LoadArtworkAsync();
            }
            catch
            {
                // Icon backfill is best-effort and must not disrupt Home.
            }
        }
    }

    private static string TruncateLabel(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..(maxLength - 1)] + "…";
    }

    private static void OpenPath(string path)
    {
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
