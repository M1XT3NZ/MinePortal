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

        SelectedJavaInstallation = JavaInstallations.FirstOrDefault(java => java.IsRecommended) ?? JavaInstallations.FirstOrDefault();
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
