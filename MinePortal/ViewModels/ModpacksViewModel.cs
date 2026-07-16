using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpacksViewModel(ICurseForgeService curseForgeService) : PageViewModelBase("Modpacks"), IInitializableViewModel
{
    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _selectedCategory = "All";

    [ObservableProperty]
    private Modpack? _selectedModpack;

    [ObservableProperty]
    private string _statusMessage = "Browse CurseForge modpacks.";

    [ObservableProperty]
    private bool _isBusy;

    public ObservableCollection<string> Categories { get; } = ["All", "Adventure", "Exploration", "Kitchen Sink", "Magic", "Quests", "RPG", "Tech", "Vanilla+"];

    public ObservableCollection<Modpack> Modpacks { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        await SearchAsync();
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        IsBusy = true;
        StatusMessage = "Searching CurseForge...";

        try
        {
            Modpacks.Clear();
            foreach (var modpack in await curseForgeService.SearchModpacksAsync(SearchQuery, SelectedCategory))
            {
                Modpacks.Add(modpack);
            }

            SelectedModpack = Modpacks.FirstOrDefault();
            StatusMessage = $"{Modpacks.Count} modpack(s) found.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"CurseForge search failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedModpack))]
    private async Task InstallAsync()
    {
        if (SelectedModpack is null)
        {
            StatusMessage = "Select a modpack first.";
            return;
        }

        IsBusy = true;
        StatusMessage = $"Installing {SelectedModpack.Name}. Progress is available on Downloads.";

        try
        {
            var instance = await curseForgeService.InstallModpackAsync(SelectedModpack);
            StatusMessage = $"{instance.Name} installed.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Install failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedModpack))]
    private void Update()
    {
        StatusMessage = SelectedModpack is null ? "Select a modpack first." : $"Update check queued for {SelectedModpack.Name}.";
    }

    private bool HasSelectedModpack()
    {
        return SelectedModpack is not null && !IsBusy;
    }

    partial void OnSelectedModpackChanged(Modpack? value)
    {
        InstallCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        SearchCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
    }
}
