using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class PlayViewModel(
    IInstanceService instanceService,
    ILauncherService launcherService,
    ISettingsService settingsService) : PageViewModelBase("Play"), IInitializableViewModel
{
    [ObservableProperty]
    private MinecraftInstance? _selectedInstance;

    [ObservableProperty]
    private string _launchOptions = "-Xmx6G -XX:+UseG1GC";

    [ObservableProperty]
    private string _gameStatus = "Select an instance to play.";

    public ObservableCollection<MinecraftInstance> Instances { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        Instances.Clear();
        foreach (var instance in await instanceService.GetInstancesAsync())
        {
            Instances.Add(instance);
        }

        SelectedInstance = Instances.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(CanLaunch))]
    private async Task LaunchAsync()
    {
        if (SelectedInstance is null)
        {
            return;
        }

        try
        {
            GameStatus = $"Preparing {SelectedInstance.Name}...";
            await launcherService.LaunchAsync(SelectedInstance, await settingsService.LoadAsync());
            GameStatus = $"{SelectedInstance.Name} process started.";
        }
        catch (Exception exception)
        {
            GameStatus = $"Launch failed: {exception.Message}";
        }
    }

    private bool CanLaunch()
    {
        return SelectedInstance is not null;
    }

    partial void OnSelectedInstanceChanged(MinecraftInstance? value)
    {
        GameStatus = value is null ? "Select an instance to play." : $"{value.Name} selected.";
        LaunchCommand.NotifyCanExecuteChanged();
    }
}
