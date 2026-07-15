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

    public ObservableCollection<string> Categories { get; } = ["All", "Adventure", "Kitchen Sink", "RPG", "Vanilla+"];

    public ObservableCollection<Modpack> Modpacks { get; } = [];

    [RelayCommand]
    private async Task InitializeAsync()
    {
        await SearchAsync();
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        Modpacks.Clear();
        foreach (var modpack in await curseForgeService.SearchModpacksAsync(SearchQuery, SelectedCategory))
        {
            Modpacks.Add(modpack);
        }

        SelectedModpack = Modpacks.FirstOrDefault();
        StatusMessage = $"{Modpacks.Count} modpack(s) found.";
    }

    [RelayCommand(CanExecute = nameof(HasSelectedModpack))]
    private void Install()
    {
        StatusMessage = SelectedModpack is null ? "Select a modpack first." : $"Install queued for {SelectedModpack.Name}.";
    }

    [RelayCommand(CanExecute = nameof(HasSelectedModpack))]
    private void Update()
    {
        StatusMessage = SelectedModpack is null ? "Select a modpack first." : $"Update check queued for {SelectedModpack.Name}.";
    }

    private bool HasSelectedModpack()
    {
        return SelectedModpack is not null;
    }

    partial void OnSelectedModpackChanged(Modpack? value)
    {
        InstallCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
    }
}
