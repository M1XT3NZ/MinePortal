using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class SettingsViewModel(
    ISettingsService settingsService,
    IJavaService javaService,
    IJavaRuntimeInstaller javaRuntimeInstaller,
    IFilePickerService filePickerService) : PageViewModelBase("Settings"), IInitializableViewModel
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

    public ObservableCollection<string> Themes { get; } = ["Dark", "Light", "System"];

    public ObservableCollection<string> Languages { get; } = ["English", "Deutsch", "Español", "Français"];

    public ObservableCollection<JavaInstallation> JavaInstallations { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        Settings = await settingsService.LoadAsync();
        await RefreshJavaInstallationsAsync();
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

        await settingsService.SaveAsync(Settings);
        StatusMessage = "Settings saved.";
    }

    partial void OnIsInstallingJavaRuntimeChanged(bool value)
    {
        InstallJavaRuntimeCommand.NotifyCanExecuteChanged();
        CancelJavaRuntimeInstallCommand.NotifyCanExecuteChanged();
    }
}
