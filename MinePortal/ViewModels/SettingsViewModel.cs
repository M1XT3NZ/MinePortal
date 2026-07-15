using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class SettingsViewModel(
    ISettingsService settingsService,
    IJavaService javaService,
    IJavaRuntimeInstaller javaRuntimeInstaller) : PageViewModelBase("Settings"), IInitializableViewModel
{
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
        IsInstallingJavaRuntime = true;
        StatusMessage = "Installing recommended Java runtime. Progress is available on the Downloads page.";

        try
        {
            await javaRuntimeInstaller.InstallRecommendedRuntimeAsync();
            await RefreshJavaInstallationsAsync();
            StatusMessage = SelectedJavaInstallation is null
                ? "Java runtime installation completed, but no Java executable was detected. Check the Downloads page for errors."
                : $"Java runtime installed: {SelectedJavaInstallation.Version}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Java runtime installation failed: {exception.Message}";
        }
        finally
        {
            IsInstallingJavaRuntime = false;
        }
    }

    [RelayCommand]
    private async Task RefreshJavaAsync()
    {
        await RefreshJavaInstallationsAsync();
    }

    private async Task RefreshJavaInstallationsAsync()
    {
        JavaInstallations.Clear();
        foreach (var installation in await javaService.FindInstallationsAsync())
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
    }
}
