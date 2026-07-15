using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class SettingsViewModel(
    ISettingsService settingsService,
    IJavaService javaService) : PageViewModelBase("Settings"), IInitializableViewModel
{
    [ObservableProperty]
    private LauncherSettings _settings = new();

    [ObservableProperty]
    private JavaInstallation? _selectedJavaInstallation;

    [ObservableProperty]
    private string _statusMessage = "Launcher settings are loaded.";

    [ObservableProperty]
    private string _javaDetectionSummary = "Java installations have not been scanned yet.";

    public ObservableCollection<string> Themes { get; } = ["Dark", "Light", "System"];

    public ObservableCollection<string> Languages { get; } = ["English", "Deutsch", "Español", "Français"];

    public ObservableCollection<JavaInstallation> JavaInstallations { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        Settings = await settingsService.LoadAsync();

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
}
