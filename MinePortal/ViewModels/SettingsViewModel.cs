using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class SettingsViewModel(
    ISettingsService settingsService,
    IJavaService javaService,
    IJavaRuntimeInstaller javaRuntimeInstaller,
    IFilePickerService filePickerService,
    ILauncherUpdateService launcherUpdateService,
    IPluginService pluginService) : PageViewModelBase("Settings"), IInitializableViewModel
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
    private string _updateStatusMessage = $"MinePortal {Constants.ApplicationVersion}";

    [ObservableProperty]
    private LauncherUpdateCheckResult? _updateCheckResult;

    [ObservableProperty]
    private string _pluginsStatusMessage = "Plugins have not been scanned yet.";

    public ObservableCollection<string> Themes { get; } = ["Dark", "Light", "System"];

    // Localization is not implemented yet — keep Settings honest.
    public ObservableCollection<string> Languages { get; } = ["English"];

    public string LanguageAvailabilityNote => "English only for now. Additional languages will ship with localization.";

    public bool HasUpdateReleaseNotes =>
        !string.IsNullOrWhiteSpace(UpdateCheckResult?.ReleaseNotes);

    public ObservableCollection<JavaInstallation> JavaInstallations { get; } = [];

    public ObservableCollection<LoadedPluginInfo> Plugins { get; } = [];

    public string CurrentVersionLabel => $"Version {Constants.ApplicationVersion}";

    public string PluginsDirectoryLabel => pluginService.PluginsDirectory;

    public bool CanOpenUpdateDownload => UpdateCheckResult?.UpdateAvailable == true
                                         && !string.IsNullOrWhiteSpace(UpdateCheckResult.DownloadUrl);

    [RelayCommand]
    private async Task InitializeAsync()
    {
        Settings = await settingsService.LoadAsync();
        Settings.Language = "English";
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
            OnPropertyChanged(nameof(CanOpenUpdateDownload));
            OpenUpdateDownloadCommand.NotifyCanExecuteChanged();
            DownloadUpdateCommand.NotifyCanExecuteChanged();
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
        try
        {
            await launcherUpdateService.DownloadUpdateAsync(UpdateCheckResult);
            StatusMessage = "Update package downloaded. See Downloads and the updates folder.";
            UpdateStatusMessage = StatusMessage;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Update download cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Update download failed: {exception.Message}";
            ReportError(StatusMessage);
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private async Task RefreshPluginsAsync()
    {
        try
        {
            await pluginService.LoadPluginsAsync();
            Plugins.Clear();
            foreach (var plugin in pluginService.LoadedPlugins)
            {
                Plugins.Add(plugin);
            }

            PluginsStatusMessage = Plugins.Count == 0
                ? $"No plugins loaded. Drop .dll files into {pluginService.PluginsDirectory}."
                : $"{Plugins.Count} plugin entr{(Plugins.Count == 1 ? "y" : "ies")}.";
        }
        catch (Exception exception)
        {
            PluginsStatusMessage = $"Could not load plugins: {exception.Message}";
            ReportError(PluginsStatusMessage);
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

        JavaDetectionSummary = JavaInstallations.Count == 0
            ? "No Java runtime was detected. Set a Java executable path manually or install Java before launching Minecraft."
            : $"{JavaInstallations.Count} Java installation(s) detected.";

        StatusMessage = JavaInstallations.Count == 0
            ? "Settings loaded. Java is not currently detected."
            : "Launcher settings are loaded.";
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
    private async Task SaveAsync()
    {
        if (SelectedJavaInstallation is not null)
        {
            Settings.JavaExecutablePath = SelectedJavaInstallation.Path;
        }

        Settings.Language = "English";
        await settingsService.SaveAsync(Settings);
        ApplyTheme(Settings.Theme);
        StatusMessage = "Settings saved.";
    }

    partial void OnIsInstallingJavaRuntimeChanged(bool value)
    {
        InstallJavaRuntimeCommand.NotifyCanExecuteChanged();
        CancelJavaRuntimeInstallCommand.NotifyCanExecuteChanged();
    }

    partial void OnUpdateCheckResultChanged(LauncherUpdateCheckResult? value)
    {
        OnPropertyChanged(nameof(CanOpenUpdateDownload));
        OnPropertyChanged(nameof(HasUpdateReleaseNotes));
        OpenUpdateDownloadCommand.NotifyCanExecuteChanged();
        DownloadUpdateCommand.NotifyCanExecuteChanged();
    }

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
