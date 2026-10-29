using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class HomeViewModel : PageViewModelBase, IInitializableViewModel
{
    private readonly IInstanceService _instanceService;
    private readonly ILauncherService _launcherService;
    private readonly ISettingsService _settingsService;
    private readonly IAuthenticationService _authenticationService;
    private readonly INavigationService _navigationService;
    private bool _isSubscribedToAccount;

    [ObservableProperty]
    private string _statusMessage = "Ready";

    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private Account? _currentAccount;

    public HomeViewModel(
        IInstanceService instanceService,
        ILauncherService launcherService,
        ISettingsService settingsService,
        IAuthenticationService authenticationService,
        INavigationService navigationService)
        : base("Home")
    {
        _instanceService = instanceService;
        _launcherService = launcherService;
        _settingsService = settingsService;
        _authenticationService = authenticationService;
        _navigationService = navigationService;
    }

    public ObservableCollection<PackTileViewModel> InstanceTiles { get; } = [];

    public bool HasInstances => InstanceTiles.Count > 0;

    public bool ShowEmptyInstances => !IsLoading && !HasInstances;

    public string AccountDisplayName => CurrentAccount?.Username ?? "Not signed in";

    public string AccountDetail => CurrentAccount?.Email ?? "Sign in with Microsoft to launch online.";

    public bool IsAccountSignedIn => CurrentAccount is not null;

    public string InstanceCountLabel => InstanceTiles.Count == 1
        ? "1 instance"
        : $"{InstanceTiles.Count} instances";

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsLoading = true;
        try
        {
            if (!_isSubscribedToAccount)
            {
                _authenticationService.CurrentAccountChanged += OnAccountChanged;
                _isSubscribedToAccount = true;
            }

            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
            await RefreshInstancesAsync();
            StatusMessage = HasInstances ? "Ready" : "Create an instance to get started.";
        }
        finally
        {
            IsLoading = false;
            NotifyHomeState();
        }
    }

    [RelayCommand]
    private void CreateInstance()
    {
        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForCreate());
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        try
        {
            StatusMessage = "Starting Microsoft login...";
            CurrentAccount = await _authenticationService.LoginWithMicrosoftAsync();
            StatusMessage = $"Signed in as {CurrentAccount.Username}.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Microsoft login failed: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    [RelayCommand]
    private void GoToAccounts()
    {
        _navigationService.NavigateTo<AccountsViewModel>();
    }

    [RelayCommand]
    private void GoToDiscover()
    {
        _navigationService.NavigateTo<ModpacksViewModel>();
    }

    [RelayCommand]
    private void GoToLibrary()
    {
        _navigationService.NavigateTo<InstancesViewModel>();
    }

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(AccountDetail));
        OnPropertyChanged(nameof(IsAccountSignedIn));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyInstances));
    }

    private async Task RefreshInstancesAsync()
    {
        var instances = await _instanceService.GetInstancesAsync();

        InstanceTiles.Clear();
        foreach (var instance in instances.OrderByDescending(instance => instance.LastPlayed ?? DateTimeOffset.MinValue))
        {
            InstanceTiles.Add(new PackTileViewModel(
                instance,
                tile => LaunchInstanceAsync(tile.Instance),
                tile => OpenInstanceFolderAsync(tile.Instance),
                tile =>
                {
                    OpenInstanceSettings(tile.Instance);
                    return Task.CompletedTask;
                },
                instance.Type == InstanceType.CurseForge
                    ? tile =>
                    {
                        RepairInstance(tile.Instance);
                        return Task.CompletedTask;
                    }
                    : null));
        }

        NotifyHomeState();
    }

    private async Task LaunchInstanceAsync(MinecraftInstance instance)
    {
        try
        {
            StatusMessage = $"Launching {instance.Name}...";
            await _launcherService.LaunchAsync(instance, await _settingsService.LoadAsync());
            StatusMessage = $"{instance.Name} launch command prepared.";
        }
        catch (JavaCompatibilityException exception)
        {
            StatusMessage = exception.Message;
            ReportError(exception.Message);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Launch failed: {exception.Message}";
            ReportError(StatusMessage);
        }
    }

    private async Task OpenInstanceFolderAsync(MinecraftInstance instance)
    {
        var settings = await _settingsService.LoadAsync();
        var path = string.IsNullOrWhiteSpace(instance.GameDirectory)
            ? settings.MinecraftDirectory
            : instance.GameDirectory;

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            StatusMessage = "Instance folder is not available yet.";
            return;
        }

        OpenPath(path);
        StatusMessage = $"Opened folder for {instance.Name}.";
    }

    private void OpenInstanceSettings(MinecraftInstance instance)
    {
        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForEdit(instance.Id));
    }

    private void RepairInstance(MinecraftInstance instance)
    {
        _navigationService.NavigateTo<InstancesViewModel>(viewModel =>
        {
            viewModel.PendingSelectedInstanceId = instance.Id;
            viewModel.PendingRepairOnInitialize = true;
        });
    }

    private void OnAccountChanged(object? sender, Account? account)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() => CurrentAccount = account);
    }

    private void NotifyHomeState()
    {
        OnPropertyChanged(nameof(HasInstances));
        OnPropertyChanged(nameof(ShowEmptyInstances));
        OnPropertyChanged(nameof(InstanceCountLabel));
    }

    private static void OpenPath(string path)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo("explorer", $"\"{path}\"") { UseShellExecute = true });
            return;
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", path);
            return;
        }

        Process.Start("xdg-open", path);
    }
}
