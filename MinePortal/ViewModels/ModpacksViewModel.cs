using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class ModpacksViewModel(ICurseForgeService curseForgeService) : PageViewModelBase("Discover"), IInitializableViewModel
{
    private CancellationTokenSource? _installCancellationSource;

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

        var cancellationSource = new CancellationTokenSource();
        _installCancellationSource?.Dispose();
        _installCancellationSource = cancellationSource;
        IsBusy = true;
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
        StatusMessage = $"Installing {SelectedModpack.Name}. Progress is available on Downloads.";

        try
        {
            var instance = await curseForgeService.InstallModpackAsync(SelectedModpack, cancellationSource.Token);
            StatusMessage = $"{instance.Name} installed.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Modpack installation cancelled.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Install failed: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
            if (ReferenceEquals(_installCancellationSource, cancellationSource))
            {
                cancellationSource.Dispose();
                _installCancellationSource = null;
            }

            OnPropertyChanged(nameof(CanCancelInstall));
            CancelInstallCommand.NotifyCanExecuteChanged();
        }
    }

    public bool CanCancelInstall => IsBusy
                                    && _installCancellationSource is { IsCancellationRequested: false };

    [RelayCommand(CanExecute = nameof(CanCancelInstall))]
    private void CancelInstall()
    {
        if (_installCancellationSource is not { IsCancellationRequested: false } cancellationSource)
        {
            return;
        }

        StatusMessage = "Cancelling modpack installation...";
        cancellationSource.Cancel();
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
    }

    private bool HasSelectedModpack()
    {
        return SelectedModpack is not null && !IsBusy;
    }

    partial void OnSelectedModpackChanged(Modpack? value)
    {
        InstallCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        SearchCommand.NotifyCanExecuteChanged();
        InstallCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCancelInstall));
        CancelInstallCommand.NotifyCanExecuteChanged();
    }
}
