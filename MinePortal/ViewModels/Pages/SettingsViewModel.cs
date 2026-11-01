using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public enum SettingsTab
{
    General,
    Java,
    Updates,
    Advanced
}

public sealed partial class SettingsViewModel(
    ISettingsService settingsService,
    IJavaService javaService,
    IJavaRuntimeInstaller javaRuntimeInstaller,
    IFilePickerService filePickerService,
    ILauncherUpdateService launcherUpdateService,
    IConfirmationDialogService confirmationDialogService) : PageViewModelBase("Settings"), IInitializableViewModel
{
    private const int AutoSaveDelayMilliseconds = 450;
    private CancellationTokenSource? _runtimeInstallCancellationSource;
    private CancellationTokenSource? _autoSaveCancellationSource;
    private bool _suppressAutoSave;
    private bool _subscribedToLanguageChanges;
    private bool _javaInstallationsLoaded;
    private LauncherSettings? _settingsSubscription;

    [ObservableProperty]
    private LauncherSettings _settings = new();

    [ObservableProperty]
    private SettingsTab _selectedTab = SettingsTab.General;

    [ObservableProperty]
    private JavaInstallation? _selectedJavaInstallation;

    [ObservableProperty]
    private string _statusMessage = LocalizationLoader.Get("Settings.AutosaveHint", "Changes save automatically.");

    [ObservableProperty]
    private string _javaDetectionSummary = LocalizationLoader.Get(
        "Settings.JavaNotScanned",
        "Java installations have not been scanned yet.");

    [ObservableProperty]
    private bool _isInstallingJavaRuntime;

    [ObservableProperty]
    private bool _isCheckingUpdates;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private bool _isApplyingUpdate;

    [ObservableProperty]
    private string _updateStatusMessage = LocalizationLoader.Format(
        "Settings.UpdateVersionLabel",
        "MinePortal {0}",
        Constants.ApplicationVersion);

    [ObservableProperty]
    private LauncherUpdateCheckResult? _updateCheckResult;

    public ObservableCollection<string> Themes { get; } = ["Dark", "Light", "System"];

    public ObservableCollection<PackUpdateChannel> PackUpdateChannels { get; } =
        [PackUpdateChannel.Release, PackUpdateChannel.Beta, PackUpdateChannel.Alpha];

    public ObservableCollection<string> Languages { get; } = new(LocalizationLoader.SupportedLanguages);

    [ObservableProperty]
    private string _selectedLanguage = "English";

    public bool HasUpdateReleaseNotes =>
        !string.IsNullOrWhiteSpace(UpdateCheckResult?.ReleaseNotes);

    public ObservableCollection<JavaInstallation> JavaInstallations { get; } = [];

    public string CurrentVersionLabel =>
        LocalizationLoader.Format("Settings.VersionLabel", "Version {0}", Constants.ApplicationVersion);

    public bool CanOpenUpdateDownload => UpdateCheckResult?.UpdateAvailable == true
                                         && !string.IsNullOrWhiteSpace(UpdateCheckResult.DownloadUrl);

    public bool CanApplyUpdate => UpdateCheckResult?.UpdateAvailable == true
                                  && !string.IsNullOrWhiteSpace(UpdateCheckResult.AvailableVersion)
                                  && !IsApplyingUpdate
                                  && !IsDownloadingUpdate;

    public bool IsGeneralTab => SelectedTab == SettingsTab.General;

    public bool IsJavaTab => SelectedTab == SettingsTab.Java;

    public bool IsUpdatesTab => SelectedTab == SettingsTab.Updates;

    public bool IsAdvancedTab => SelectedTab == SettingsTab.Advanced;

    [RelayCommand]
    private async Task InitializeAsync()
    {
        EnsureLanguageSubscription();
        _suppressAutoSave = true;
        try
        {
            Settings = await settingsService.LoadAsync();
            SelectedLanguage = LocalizationLoader.Normalize(Settings.Language);
            Settings.Language = SelectedLanguage;
            LocalizationLoader.Apply(SelectedLanguage);
            ApplyTheme(Settings.Theme);
            await RefreshJavaInstallationsAsync();
            StatusMessage = LocalizationLoader.Get("Settings.AutosaveHint", "Changes save automatically.");
            OnPropertyChanged(nameof(CurrentVersionLabel));
        }
        finally
        {
            _suppressAutoSave = false;
        }

        if (Settings.EnableAutomaticUpdates)
        {
            await CheckForUpdatesAsync();
        }
    }

    [RelayCommand]
    private void SelectGeneralTab() => SelectedTab = SettingsTab.General;

    [RelayCommand]
    private void SelectJavaTab() => SelectedTab = SettingsTab.Java;

    [RelayCommand]
    private void SelectUpdatesTab() => SelectedTab = SettingsTab.Updates;

    [RelayCommand]
    private void SelectAdvancedTab() => SelectedTab = SettingsTab.Advanced;

    [RelayCommand(CanExecute = nameof(CanInstallJavaRuntime))]
    private async Task InstallJavaRuntimeAsync()
    {
        var cancellationSource = new CancellationTokenSource();
        _runtimeInstallCancellationSource?.Dispose();
        _runtimeInstallCancellationSource = cancellationSource;
        IsInstallingJavaRuntime = true;
        StatusMessage = "Installing recommended Java runtime. Progress is available on the Downloads page.";

        try
        {
            await javaRuntimeInstaller.InstallRecommendedRuntimeAsync(cancellationSource.Token);
            javaService.InvalidateDiscoveryCache();
            await RefreshJavaInstallationsAsync(cancellationSource.Token);
            StatusMessage = SelectedJavaInstallation is null
                ? "Java runtime installation completed, but no Java executable was detected. Check the Downloads page for errors."
                : $"Java runtime installed: {SelectedJavaInstallation.Version}.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Java runtime installation cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Java runtime installation failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsInstallingJavaRuntime = false;
            if (ReferenceEquals(_runtimeInstallCancellationSource, cancellationSource))
            {
                cancellationSource.Dispose();
                _runtimeInstallCancellationSource = null;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanCancelRuntimeInstall))]
    private void CancelJavaRuntimeInstall()
    {
        if (_runtimeInstallCancellationSource is not { IsCancellationRequested: false } cancellationSource)
        {
            return;
        }

        StatusMessage = "Cancelling Java runtime installation...";
        cancellationSource.Cancel();
        CancelJavaRuntimeInstallCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private async Task BrowseJavaExecutableAsync()
    {
        try
        {
            var selectedPath = await filePickerService.PickExecutableAsync(
                "Select Java executable",
                Settings.JavaExecutablePath);
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                Settings.JavaExecutablePath = selectedPath;
                SelectedJavaInstallation = JavaInstallations.FirstOrDefault(java => java.Path == selectedPath);
                ScheduleAutoSave();
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the file picker: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task BrowseMinecraftDirectoryAsync()
    {
        try
        {
            var selectedPath = await filePickerService.PickFolderAsync(
                "Select Minecraft directory",
                Settings.MinecraftDirectory);
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                Settings.MinecraftDirectory = selectedPath;
                ScheduleAutoSave();
            }
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open the folder picker: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task RefreshJavaAsync()
    {
        javaService.InvalidateDiscoveryCache();
        await RefreshJavaInstallationsAsync();
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        IsCheckingUpdates = true;
        try
        {
            UpdateCheckResult = await launcherUpdateService.CheckForUpdatesAsync();
            UpdateStatusMessage = UpdateCheckResult.Message;
            StatusMessage = UpdateCheckResult.Message;
        }
        catch (Exception exception)
        {
            UpdateStatusMessage = $"Update check failed: {exception.Message}";
            ReportError(UpdateStatusMessage);
        }
        finally
        {
            IsCheckingUpdates = false;
            NotifyUpdateCommands();
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenUpdateDownload))]
    private async Task OpenUpdateDownloadAsync()
    {
        if (UpdateCheckResult is null)
        {
            return;
        }

        try
        {
            await launcherUpdateService.OpenDownloadPageAsync(UpdateCheckResult);
            StatusMessage = "Opened the update download page.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open update download: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(CanOpenUpdateDownload))]
    private async Task DownloadUpdateAsync()
    {
        if (UpdateCheckResult is null)
        {
            return;
        }

        IsDownloadingUpdate = true;
        NotifyUpdateCommands();
        try
        {
            await launcherUpdateService.DownloadUpdateAsync(UpdateCheckResult);
            StatusMessage = "Update package downloaded. See Downloads and the updates folder.";
            UpdateStatusMessage = StatusMessage;

            if (Settings.AutoApplyUpdates)
            {
                await ApplyUpdateCoreAsync(confirm: false);
            }
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Update download cancelled.";
            UpdateStatusMessage = StatusMessage;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update download failed: {exception.Message}";
            UpdateStatusMessage = StatusMessage;
            ReportError(StatusMessage);
        }
        finally
        {
            IsDownloadingUpdate = false;
            NotifyUpdateCommands();
        }
    }

    [RelayCommand(CanExecute = nameof(CanApplyUpdate))]
    private async Task DownloadAndApplyUpdateAsync()
    {
        if (UpdateCheckResult is null)
        {
            return;
        }

        var confirmed = await confirmationDialogService.ConfirmActionAsync(
            "Apply launcher update",
            "Download and apply update?",
            $"MinePortal {UpdateCheckResult.AvailableVersion} will download (if needed), then restart to replace the installed files.",
            "Download and apply");
        if (!confirmed)
        {
            return;
        }

        await ApplyUpdateCoreAsync(confirm: false);
    }

    private async Task ApplyUpdateCoreAsync(bool confirm)
    {
        if (UpdateCheckResult is null)
        {
            return;
        }

        if (confirm)
        {
            var confirmed = await confirmationDialogService.ConfirmActionAsync(
                "Apply launcher update",
                "Apply update now?",
                $"MinePortal {UpdateCheckResult.AvailableVersion} will restart to replace the installed files.",
                "Apply now");
            if (!confirmed)
            {
                return;
            }
        }

        IsApplyingUpdate = true;
        NotifyUpdateCommands();
        try
        {
            UpdateStatusMessage = "Preparing update apply script and restart…";
            await launcherUpdateService.ApplyUpdateAsync(UpdateCheckResult);
            StatusMessage = "Update apply started. MinePortal will exit and relaunch.";
            UpdateStatusMessage = StatusMessage;
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update apply failed: {exception.Message}";
            UpdateStatusMessage = StatusMessage;
            ReportError(StatusMessage);
        }
        finally
        {
            IsApplyingUpdate = false;
            NotifyUpdateCommands();
        }
    }

    private async Task RefreshJavaInstallationsAsync(CancellationToken cancellationToken = default)
    {
        JavaInstallations.Clear();
        foreach (var installation in await javaService.FindInstallationsAsync(cancellationToken))
        {
            JavaInstallations.Add(installation);
        }

        SelectedJavaInstallation = JavaInstallations.FirstOrDefault(java => java.Path == Settings.JavaExecutablePath)
                                   ?? JavaInstallations.FirstOrDefault(java => java.IsRecommended)
                                   ?? JavaInstallations.FirstOrDefault();

        _javaInstallationsLoaded = true;
        RefreshJavaDetectionSummaryText();
        if (JavaInstallations.Count == 0)
        {
            StatusMessage = LocalizationLoader.Get(
                "Settings.LoadedNoJava",
                "Settings loaded. Java is not currently detected — install or browse before launching.");
        }
        else
        {
            StatusMessage = LocalizationLoader.Get("Settings.Loaded", "Launcher settings are loaded.");
        }
    }

    private void NotifyUpdateCommands()
    {
        OnPropertyChanged(nameof(CanOpenUpdateDownload));
        OnPropertyChanged(nameof(CanApplyUpdate));
        OpenUpdateDownloadCommand.NotifyCanExecuteChanged();
        DownloadUpdateCommand.NotifyCanExecuteChanged();
        DownloadAndApplyUpdateCommand.NotifyCanExecuteChanged();
    }

    private bool CanInstallJavaRuntime()
    {
        return !IsInstallingJavaRuntime;
    }

    private bool CanCancelRuntimeInstall()
    {
        return IsInstallingJavaRuntime
               && _runtimeInstallCancellationSource is { IsCancellationRequested: false };
    }

    [RelayCommand]
    private void OpenSupport()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Constants.SupportUrl)
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            StatusMessage = $"Could not open Support: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private async Task SaveAsync() => await PersistSettingsAsync(showSavedMessage: true);

    private void ScheduleAutoSave()
    {
        if (_suppressAutoSave)
        {
            return;
        }

        _autoSaveCancellationSource?.Cancel();
        _autoSaveCancellationSource?.Dispose();
        var cancellationSource = new CancellationTokenSource();
        _autoSaveCancellationSource = cancellationSource;
        _ = DebouncedPersistAsync(cancellationSource.Token);
    }

    private async Task DebouncedPersistAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(AutoSaveDelayMilliseconds, cancellationToken);
            await PersistSettingsAsync(showSavedMessage: true);
        }
        catch (OperationCanceledException)
        {
            // A newer edit superseded this save.
        }
    }

    private async Task PersistSettingsAsync(bool showSavedMessage)
    {
        if (SelectedJavaInstallation is not null)
        {
            Settings.JavaExecutablePath = SelectedJavaInstallation.Path;
        }

        Settings.Language = LocalizationLoader.Normalize(SelectedLanguage);
        await settingsService.SaveAsync(Settings);
        LocalizationLoader.Apply(Settings.Language);
        ApplyTheme(Settings.Theme);
        if (showSavedMessage)
        {
            StatusMessage = LocalizationLoader.Get("Settings.Saved", "Saved.");
        }
    }

    partial void OnSettingsChanged(LauncherSettings value)
    {
        if (_settingsSubscription is not null)
        {
            _settingsSubscription.PropertyChanged -= OnSettingsPropertyChanged;
        }

        _settingsSubscription = value;
        if (_settingsSubscription is not null)
        {
            _settingsSubscription.PropertyChanged += OnSettingsPropertyChanged;
        }
    }

    private void OnSettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LauncherSettings.Theme))
        {
            ApplyTheme(Settings.Theme);
        }

        ScheduleAutoSave();
    }

    partial void OnSelectedTabChanged(SettingsTab value)
    {
        OnPropertyChanged(nameof(IsGeneralTab));
        OnPropertyChanged(nameof(IsJavaTab));
        OnPropertyChanged(nameof(IsUpdatesTab));
        OnPropertyChanged(nameof(IsAdvancedTab));
    }

    partial void OnSelectedJavaInstallationChanged(JavaInstallation? value)
    {
        if (value is null || _suppressAutoSave)
        {
            return;
        }

        Settings.JavaExecutablePath = value.Path;
        ScheduleAutoSave();
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        var normalized = LocalizationLoader.Normalize(value);
        Settings.Language = normalized;
        LocalizationLoader.Apply(normalized);
        StatusMessage = LocalizationLoader.Get("Settings.AutosaveHint", "Changes save automatically.");
        OnPropertyChanged(nameof(CurrentVersionLabel));
        RefreshLocalizedChrome();
        ScheduleAutoSave();
    }

    partial void OnIsInstallingJavaRuntimeChanged(bool value)
    {
        InstallJavaRuntimeCommand.NotifyCanExecuteChanged();
        CancelJavaRuntimeInstallCommand.NotifyCanExecuteChanged();
    }

    partial void OnUpdateCheckResultChanged(LauncherUpdateCheckResult? value)
    {
        OnPropertyChanged(nameof(HasUpdateReleaseNotes));
        NotifyUpdateCommands();
    }

    partial void OnIsDownloadingUpdateChanged(bool value) => NotifyUpdateCommands();

    partial void OnIsApplyingUpdateChanged(bool value) => NotifyUpdateCommands();

    private static void ApplyTheme(string theme)
    {
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = theme.Equals("System", StringComparison.OrdinalIgnoreCase)
            ? ThemeVariant.Default
            : theme.Equals("Light", StringComparison.OrdinalIgnoreCase)
                ? ThemeVariant.Light
                : ThemeVariant.Dark;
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
        OnPropertyChanged(nameof(CurrentVersionLabel));
        RefreshJavaDetectionSummaryText();
    }

    private void RefreshJavaDetectionSummaryText()
    {
        if (!_javaInstallationsLoaded)
        {
            JavaDetectionSummary = LocalizationLoader.Get(
                "Settings.JavaNotScanned",
                "Java installations have not been scanned yet.");
            return;
        }

        if (JavaInstallations.Count == 0)
        {
            JavaDetectionSummary = LocalizationLoader.Get(
                "Settings.JavaNotDetected",
                "No Java runtime was detected. Use Install runtime, Browse for a java executable, or install a JDK (Adoptium, SDKMAN, Scoop, Chocolatey). Instances using “Launcher default” need a global Java path before launch.");
            return;
        }

        JavaDetectionSummary = LocalizationLoader.Format(
            "Settings.JavaDetectedSummary",
            "{0} Java installation(s) detected. Global default applies to instances that use “Launcher default”.",
            JavaInstallations.Count);
    }
}
