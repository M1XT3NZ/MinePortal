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
    private readonly ILauncherUpdateService _launcherUpdateService;
    private bool _startupCompleted;

    [ObservableProperty]
    private ViewModelBase? _currentViewModel;

    [ObservableProperty]
    private Account? _currentAccount;

    [ObservableProperty]
    private string _themeLabel = "Dark";

    [ObservableProperty]
    private bool _isSidebarCollapsed;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isStarting = true;

    [ObservableProperty]
    private double _sidebarWidth = 240;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLauncherUpdateBanner))]
    private string _launcherUpdateBanner = string.Empty;

    public MainWindowViewModel(
        INavigationService navigationService,
        IAuthenticationService authenticationService,
        ISettingsService settingsService,
        ILauncherUpdateService launcherUpdateService)
    {
        _navigationService = navigationService;
        _authenticationService = authenticationService;
        _settingsService = settingsService;
        _launcherUpdateService = launcherUpdateService;

        NavigationItems =
        [
            new("Home", "Home", typeof(HomeViewModel), Navigate),
            new("Browse", "Browse", typeof(ModpacksViewModel), Navigate),
            new("Downloads", "Down", typeof(DownloadsViewModel), Navigate),
            new("Account", "Acct", typeof(AccountsViewModel), Navigate),
            new("Settings", "Set", typeof(SettingsViewModel), Navigate)
        ];

        _navigationService.CurrentViewModelChanged += (_, viewModel) =>
        {
            CurrentViewModel = viewModel;
            UpdateNavigationSelection(viewModel.GetType());
        };

        _authenticationService.CurrentAccountChanged += (_, account) => CurrentAccount = account;

        // Home is intentionally not created here — CompleteStartup runs after the window paints.
        UpdateNavigationSelection(typeof(HomeViewModel));
    }

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    public string AccountDisplayName => CurrentAccount is null
        ? "Not signed in"
        : CurrentAccount.NeedsReauthentication
            ? $"{CurrentAccount.Username} (sign in)"
            : CurrentAccount.Username;

    public string PageDescription => CurrentViewModel switch
    {
        HomeViewModel => "Pick a pack and press Play.",
        InstanceDetailViewModel => "Play this pack or change its mods and settings.",
        ModpacksViewModel => "Search CurseForge or Modrinth and install a pack.",
        DownloadsViewModel => "See installs and updates that are in progress.",
        AccountsViewModel => "Sign in with Microsoft to play online.",
        SettingsViewModel => "Memory, Java, folders, and appearance.",
        InstanceEditorViewModel => "Name, version, mods, Java, and advanced options.",
        _ => "Install packs, play Minecraft, and manage your library."
    };

    public bool IsAccountSignedIn => CurrentAccount is not null && !CurrentAccount.NeedsReauthentication;

    public string SidebarToggleLabel => IsSidebarCollapsed ? "Expand menu" : "Collapse menu";

    public string AddInstanceLabel => IsSidebarCollapsed ? "+" : "Create instance";

    public string ThemeButtonLabel => ThemeLabel == "Dark" ? "Light mode" : "Dark mode";

    public bool IsSidebarExpanded => !IsSidebarCollapsed;

    public bool HasLauncherUpdateBanner => !string.IsNullOrWhiteSpace(LauncherUpdateBanner);

    /// <summary>
    /// Called after MainWindow paints so Home DI / XAML never block the first frame.
    /// </summary>
    public void CompleteStartup()
    {
        if (_startupCompleted)
        {
            return;
        }

        _startupCompleted = true;

        if (Program.IsStartupTraceEnabled())
        {
            StartupTrace.Mark("CompleteStartup begin");
        }

        CurrentAccount = _authenticationService.CurrentAccount;
        _navigationService.NavigateTo<HomeViewModel>();

        if (Program.IsStartupTraceEnabled())
        {
            StartupTrace.Mark("Home navigated");
        }

        IsStarting = false;

        if (InitializeCommand.CanExecute(null))
        {
            InitializeCommand.Execute(null);
        }
    }

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(IsAccountSignedIn));
    }

    partial void OnCurrentViewModelChanged(ViewModelBase? value)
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
        LauncherSettings? settings = null;
        try
        {
            settings = await _settingsService.LoadAsync();
            ThemeLabel = ResolveThemeLabel(settings.Theme);
            ApplyTheme(settings.Theme);
        }
        catch
        {
            // Theme load is best-effort; keep the shell usable.
        }

        // Microsoft silent restore can take seconds — never block shell chrome on it.
        _ = RestoreAccountInBackgroundAsync();
        if (settings?.EnableAutomaticUpdates == true)
        {
            _ = CheckLauncherUpdatesInBackgroundAsync();
        }
    }

    private async Task CheckLauncherUpdatesInBackgroundAsync()
    {
        try
        {
            var result = await _launcherUpdateService.CheckForUpdatesAsync();
            if (result.UpdateAvailable)
            {
                LauncherUpdateBanner = result.Message;
            }
        }
        catch
        {
            // Startup update check is best-effort.
        }
    }

    [RelayCommand]
    private void DismissUpdateBanner()
    {
        LauncherUpdateBanner = string.Empty;
    }

    [RelayCommand]
    private void OpenUpdateSettings()
    {
        _navigationService.NavigateTo<SettingsViewModel>();
    }

    private static string ResolveThemeLabel(string theme) =>
        theme.Equals("System", StringComparison.OrdinalIgnoreCase)
            ? "System"
            : theme.Equals("Light", StringComparison.OrdinalIgnoreCase)
                ? "Light"
                : "Dark";

    private async Task RestoreAccountInBackgroundAsync()
    {
        try
        {
            CurrentAccount = await _authenticationService.GetCurrentAccountAsync();
        }
        catch
        {
            // Account restore is best-effort.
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
        // Detail/editor are Home flows — keep Home selected in the sidebar.
        var highlightType = selectedViewModelType == typeof(InstanceDetailViewModel)
                            || selectedViewModelType == typeof(InstanceEditorViewModel)
            ? typeof(HomeViewModel)
            : selectedViewModelType;

        foreach (var item in NavigationItems)
        {
            item.IsSelected = item.ViewModelType == highlightType;
        }
    }

    private static void ApplyTheme(string theme)
    {
        if (Application.Current is null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = theme.Equals("System", StringComparison.OrdinalIgnoreCase)
            ? ThemeVariant.Default
            : theme.Equals("Light", StringComparison.OrdinalIgnoreCase)
                ? ThemeVariant.Light
                : ThemeVariant.Dark;
    }
}
