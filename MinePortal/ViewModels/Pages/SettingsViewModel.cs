using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public sealed partial class SettingsViewModel(
    ISettingsService settingsService,
    IJavaService javaService,
    IJavaRuntimeInstaller javaRuntimeInstaller,
    IFilePickerService filePickerService,
    ILauncherUpdateService launcherUpdateService,
    IPluginService pluginService,
    IConfirmationDialogService confirmationDialogService) : PageViewModelBase("Settings"), IInitializableViewModel
{
    private CancellationTokenSource? _runtimeInstallCancellationSource;

    [ObservableProperty]
    private LauncherSettings _settings = new();

    [ObservableProperty]
    private JavaInstallation? _selectedJavaInstallation;

    [ObservableProperty]
    private string _statusMessage = "Launcher settings are loaded.";

    [ObservableProperty]
    private string _javaDetectionSummary = "Java installations have not been scanned yet.";

    [ObservableProperty]
    private bool _isInstallingJavaRuntime;

    [ObservableProperty]
    private bool _isCheckingUpdates;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private bool _isApplyingUpdate;

    [ObservableProperty]
    private string _updateStatusMessage = $"MinePortal {Constants.ApplicationVersion}";

    [ObservableProperty]
    private LauncherUpdateCheckResult? _updateCheckResult;

    [ObservableProperty]
    private string _pluginsStatusMessage = "Plugins have not been scanned yet.";

    [ObservableProperty]
    private string _pluginLogsText = string.Empty;

    public ObservableCollection<string> Themes { get; } = ["Dark", "Light", "System"];

    public ObservableCollection<PackUpdateChannel> PackUpdateChannels { get; } =
        [PackUpdateChannel.Release, PackUpdateChannel.Beta, PackUpdateChannel.Alpha];

    public ObservableCollection<string> Languages { get; } = new(LocalizationLoader.SupportedLanguages);

    public ObservableCollection<PluginSandboxMode> PluginSandboxModes { get; } =
        [PluginSandboxMode.InProcess, PluginSandboxMode.IsolatedProcess];

    [ObservableProperty]
    private string _selectedLanguage = "English";

    [ObservableProperty]
    private PluginSandboxMode _selectedPluginSandboxMode = PluginSandboxMode.InProcess;

    private bool _suppressSandboxChange;

    public bool HasUpdateReleaseNotes =>
        !string.IsNullOrWhiteSpace(UpdateCheckResult?.ReleaseNotes);

    public ObservableCollection<JavaInstallation> JavaInstallations { get; } = [];

    public ObservableCollection<LoadedPluginInfo> Plugins { get; } = [];

    public string CurrentVersionLabel => $"Version {Constants.ApplicationVersion}";

    public string PluginsDirectoryLabel => pluginService.PluginsDirectory;

    public bool CanOpenUpdateDownload => UpdateCheckResult?.UpdateAvailable == true
                                         && !string.IsNullOrWhiteSpace(UpdateCheckResult.DownloadUrl);

    public bool CanApplyUpdate => UpdateCheckResult?.UpdateAvailable == true
                                  && !string.IsNullOrWhiteSpace(UpdateCheckResult.AvailableVersion)
                                  && !IsApplyingUpdate
                                  && !IsDownloadingUpdate;

    [RelayCommand]
    private async Task InitializeAsync()
    {
        Settings = await settingsService.LoadAsync();
        SelectedLanguage = LocalizationLoader.Normalize(Settings.Language);
        Settings.Language = SelectedLanguage;
        _suppressSandboxChange = true;
        try
        {
            SelectedPluginSandboxMode = Settings.PluginSandboxMode;
        }
        finally
        {
            _suppressSandboxChange = false;
        }

        LocalizationLoader.Apply(SelectedLanguage);
        ApplyTheme(Settings.Theme);
        await RefreshJavaInstallationsAsync();
        await RefreshPluginsAsync();
        if (Settings.EnableAutomaticUpdates)
        {
            await CheckForUpdatesAsync();
        }
    }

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

    [RelayCommand]
    private async Task RefreshPluginsAsync()
    {
        try
        {
            await pluginService.LoadPluginsAsync();
            SyncPluginsFromService();
        }
        catch (Exception exception)
        {
            PluginsStatusMessage = $"Could not load plugins: {exception.Message}";
            ReportError(PluginsStatusMessage);
        }
    }

    [RelayCommand]
    private async Task TogglePluginEnabledAsync(LoadedPluginInfo? plugin)
    {
        if (plugin is null || string.IsNullOrWhiteSpace(plugin.Id))
        {
            return;
        }

        try
        {
            var enable = !plugin.IsEnabled;
            await pluginService.SetPluginEnabledAsync(plugin.Id, enable);
            SyncPluginsFromService();
            StatusMessage = enable
                ? $"Enabled plugin {plugin.Name}."
                : $"Disabled plugin {plugin.Name}.";
        }
        catch (Exception exception)
        {
            PluginsStatusMessage = $"Could not change plugin state: {exception.Message}";
            ReportError(PluginsStatusMessage);
        }
    }

    private void SyncPluginsFromService()
    {
        Plugins.Clear();
        foreach (var plugin in pluginService.LoadedPlugins)
        {
            Plugins.Add(plugin);
        }

        if (pluginService.SandboxMode == PluginSandboxMode.IsolatedProcess)
        {
            PluginsStatusMessage = pluginService.SandboxStatusMessage;
        }
        else
        {
            PluginsStatusMessage = Plugins.Count == 0
                ? $"No plugins loaded. Drop .dll files into {pluginService.PluginsDirectory}."
                : $"{Plugins.Count} plugin entr{(Plugins.Count == 1 ? "y" : "ies")}. {pluginService.SandboxStatusMessage}";
        }

        var logs = pluginService.Logs;
        PluginLogsText = logs.Count == 0
            ? "No plugin log lines yet."
            : string.Join(Environment.NewLine, logs.TakeLast(40));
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

        if (JavaInstallations.Count == 0)
        {
            JavaDetectionSummary =
                "No Java runtime was detected. Use Install runtime, Browse for a java executable, or install a JDK (Adoptium, SDKMAN, Scoop, Chocolatey). Instances using “Launcher default” need a global Java path before launch.";
            StatusMessage = "Settings loaded. Java is not currently detected — install or browse before launching.";
        }
        else
        {
            JavaDetectionSummary = $"{JavaInstallations.Count} Java installation(s) detected. Global default applies to instances that use “Launcher default”.";
            StatusMessage = "Launcher settings are loaded.";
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
    private async Task SaveAsync()
    {
        if (SelectedJavaInstallation is not null)
        {
            Settings.JavaExecutablePath = SelectedJavaInstallation.Path;
        }

        Settings.Language = LocalizationLoader.Normalize(SelectedLanguage);
        Settings.PluginSandboxMode = SelectedPluginSandboxMode;
        await settingsService.SaveAsync(Settings);
        LocalizationLoader.Apply(Settings.Language);
        ApplyTheme(Settings.Theme);
        StatusMessage = "Settings saved.";
    }

    partial void OnSelectedLanguageChanged(string value)
    {
        var normalized = LocalizationLoader.Normalize(value);
        Settings.Language = normalized;
        LocalizationLoader.Apply(normalized);
    }

    partial void OnSelectedPluginSandboxModeChanged(PluginSandboxMode value)
    {
        if (_suppressSandboxChange)
        {
            return;
        }

        Settings.PluginSandboxMode = value;
        _ = ApplySandboxModeAsync(value);
    }

    private async Task ApplySandboxModeAsync(PluginSandboxMode mode)
    {
        try
        {
            await pluginService.SetSandboxModeAsync(mode);
            SyncPluginsFromService();
        }
        catch (Exception exception)
        {
            PluginsStatusMessage = $"Could not change plugin sandbox: {exception.Message}";
            ReportError(PluginsStatusMessage);
        }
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
}
