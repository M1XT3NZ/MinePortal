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

    [ObservableProperty]
    private bool _isSidebarCollapsed;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private double _sidebarWidth = 240;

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
            new("Home", "Ho", typeof(HomeViewModel), Navigate),
            new("Play", "Pl", typeof(PlayViewModel), Navigate),
            new("Library", "Li", typeof(InstancesViewModel), Navigate),
            new("Discover", "Di", typeof(ModpacksViewModel), Navigate),
            new("Downloads", "Dl", typeof(DownloadsViewModel), Navigate),
            new("Accounts", "Ac", typeof(AccountsViewModel), Navigate),
            new("Settings", "Se", typeof(SettingsViewModel), Navigate)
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

    public string PageDescription => CurrentViewModel switch
    {
        HomeViewModel => "Launch recent worlds and review launcher status.",
        PlayViewModel => "Choose an instance and launch with optional JVM arguments.",
        InstancesViewModel => "Create, edit, and maintain installed instances.",
        ModpacksViewModel => "Browse and install CurseForge modpacks.",
        DownloadsViewModel => "Monitor active downloads and recent install history.",
        AccountsViewModel => "Manage Microsoft account sign-in for Minecraft.",
        SettingsViewModel => "Configure Java, memory, theme, and paths.",
        InstanceEditorViewModel => "Manage instance identity, content, Java settings, and pack versions.",
        _ => "Vanilla, CurseForge, accounts, downloads, and settings in one place."
    };

    public bool IsAccountSignedIn => CurrentAccount is not null;

    public string SidebarToggleLabel => IsSidebarCollapsed ? "Expand" : "Collapse Sidebar";

    public string AddInstanceLabel => IsSidebarCollapsed ? "+" : "+ Add Instance";

    public string ThemeButtonLabel => $"Theme · {ThemeLabel}";

    public bool IsSidebarExpanded => !IsSidebarCollapsed;

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(IsAccountSignedIn));
    }

    partial void OnCurrentViewModelChanged(ViewModelBase value)
    {
        OnPropertyChanged(nameof(PageDescription));
    }

    partial void OnIsSidebarCollapsedChanged(bool value)
    {
        SidebarWidth = value ? 72 : 240;
        OnPropertyChanged(nameof(SidebarToggleLabel));
        OnPropertyChanged(nameof(AddInstanceLabel));
        OnPropertyChanged(nameof(IsSidebarExpanded));
    }

    partial void OnThemeLabelChanged(string value)
    {
        OnPropertyChanged(nameof(ThemeButtonLabel));
    }

    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
            var settings = await _settingsService.LoadAsync();
            ThemeLabel = settings.Theme;
            ApplyTheme(settings.Theme);
        }
        finally
        {
            IsBusy = false;
        }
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

    [RelayCommand]
    private void AddInstance()
    {
        _navigationService.NavigateTo<InstanceEditorViewModel>(viewModel => viewModel.OpenForCreate());
    }

    [RelayCommand]
    private void GoToDownloads()
    {
        _navigationService.NavigateTo<DownloadsViewModel>();
    }

    [RelayCommand]
    private void GoToAccounts()
    {
        _navigationService.NavigateTo<AccountsViewModel>();
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarCollapsed = !IsSidebarCollapsed;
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
