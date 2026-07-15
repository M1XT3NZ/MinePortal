using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class HomeViewModel(
    IInstanceService instanceService,
    IMinecraftService minecraftService,
    ILauncherService launcherService,
    ISettingsService settingsService) : PageViewModelBase("Home"), IInitializableViewModel
{
    [ObservableProperty]
    private MinecraftInstance? _recentInstance;

    [ObservableProperty]
    private string _latestInstalledVersion = "Checking...";

    [ObservableProperty]
    private string _statusMessage = "Ready";

    public ObservableCollection<string> NewsItems { get; } =
    [
        "MinePortal preview shell is ready for Vanilla and CurseForge workflows.",
        "Navigation, account, settings, downloads, and instance services are injectable.",
        "Future loaders are modeled now: Fabric, Forge, NeoForge, and Quilt."
    ];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        var instances = await instanceService.GetInstancesAsync();
        RecentInstance = instances.OrderByDescending(instance => instance.LastPlayed).FirstOrDefault();

        var latestInstalled = (await minecraftService.GetAvailableVersionsAsync())
            .FirstOrDefault(version => version.IsInstalled && version.IsLatest);

        LatestInstalledVersion = latestInstalled?.Id ?? "No version installed";
    }

    [RelayCommand(CanExecute = nameof(CanQuickPlay))]
    private async Task QuickPlayAsync()
    {
        if (RecentInstance is null)
        {
            return;
        }

        StatusMessage = $"Launching {RecentInstance.Name}...";
        await launcherService.LaunchAsync(RecentInstance, await settingsService.LoadAsync());
        StatusMessage = $"{RecentInstance.Name} launch command prepared.";
    }

    private bool CanQuickPlay()
    {
        return RecentInstance is not null;
    }

    partial void OnRecentInstanceChanged(MinecraftInstance? value)
    {
        QuickPlayCommand.NotifyCanExecuteChanged();
    }
}
