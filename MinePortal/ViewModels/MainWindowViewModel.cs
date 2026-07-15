using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IAuthenticationService _authenticationService;
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private ViewModelBase _currentViewModel;

    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private string _themeLabel = "Dark";

    public MainWindowViewModel(
        INavigationService navigationService,
        IAuthenticationService authenticationService,
        ISettingsService settingsService)
    {
        _navigationService = navigationService;
        _authenticationService = authenticationService;
        _settingsService = settingsService;

        NavigationItems =
        [
            new("Home", "⌂", typeof(HomeViewModel), Navigate),
            new("Play", "▶", typeof(PlayViewModel), Navigate),
            new("Instances", "▦", typeof(InstancesViewModel), Navigate),
            new("Modpacks", "✦", typeof(ModpacksViewModel), Navigate),
            new("Downloads", "⇣", typeof(DownloadsViewModel), Navigate),
            new("Accounts", "◉", typeof(AccountsViewModel), Navigate),
            new("Settings", "⚙", typeof(SettingsViewModel), Navigate)
        ];

        _navigationService.CurrentViewModelChanged += (_, viewModel) =>
        {
            CurrentViewModel = viewModel;
            UpdateNavigationSelection(viewModel.GetType());
        };

        _authenticationService.CurrentAccountChanged += (_, account) => CurrentAccount = account;

        _navigationService.NavigateTo<HomeViewModel>();
        _currentViewModel = _navigationService.CurrentViewModel;
        UpdateNavigationSelection(typeof(HomeViewModel));
    }

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    public string AccountDisplayName => CurrentAccount?.Username ?? "Not signed in";

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(AccountDisplayName));
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
        var settings = await _settingsService.LoadAsync();
        ThemeLabel = settings.Theme;
        ApplyTheme(settings.Theme);
    }

    [RelayCommand]
    private async Task ToggleThemeAsync()
    {
        var settings = await _settingsService.LoadAsync();
        settings.Theme = settings.Theme.Equals("Dark", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
        await _settingsService.SaveAsync(settings);

        ThemeLabel = settings.Theme;
        ApplyTheme(settings.Theme);
    }

    private void Navigate(NavigationItemViewModel item)
    {
        if (item.ViewModelType == typeof(HomeViewModel))
        {
            _navigationService.NavigateTo<HomeViewModel>();
        }
        else if (item.ViewModelType == typeof(PlayViewModel))
        {
            _navigationService.NavigateTo<PlayViewModel>();
        }
        else if (item.ViewModelType == typeof(InstancesViewModel))
        {
            _navigationService.NavigateTo<InstancesViewModel>();
        }
        else if (item.ViewModelType == typeof(ModpacksViewModel))
        {
            _navigationService.NavigateTo<ModpacksViewModel>();
        }
        else if (item.ViewModelType == typeof(DownloadsViewModel))
        {
            _navigationService.NavigateTo<DownloadsViewModel>();
        }
        else if (item.ViewModelType == typeof(AccountsViewModel))
        {
            _navigationService.NavigateTo<AccountsViewModel>();
        }
        else if (item.ViewModelType == typeof(SettingsViewModel))
        {
            _navigationService.NavigateTo<SettingsViewModel>();
        }
    }

    private void UpdateNavigationSelection(Type selectedViewModelType)
    {
        foreach (var item in NavigationItems)
        {
            item.IsSelected = item.ViewModelType == selectedViewModelType;
        }
    }

    private static void ApplyTheme(string theme)
    {
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = theme.Equals("Light", StringComparison.OrdinalIgnoreCase)
            ? ThemeVariant.Light
            : ThemeVariant.Dark;
    }
}
