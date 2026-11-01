using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Shell;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IAuthenticationService _authenticationService;
    private readonly ISettingsService _settingsService;
    private readonly ILauncherUpdateService _launcherUpdateService;
    private readonly IRemoteImageService _remoteImageService;
    private bool _startupCompleted;
    private int _accountHeadLoadVersion;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccountHead))]
    private IImage? _accountHead;

    public MainWindowViewModel(
        INavigationService navigationService,
        IAuthenticationService authenticationService,
        ISettingsService settingsService,
        ILauncherUpdateService launcherUpdateService,
        IRemoteImageService remoteImageService)
    {
        _navigationService = navigationService;
        _authenticationService = authenticationService;
        _settingsService = settingsService;
        _launcherUpdateService = launcherUpdateService;
        _remoteImageService = remoteImageService;

        NavigationItems =
        [
            new(LocalizationLoader.Get("Nav.Home", "Home"), "Home", typeof(HomeViewModel), Navigate),
            new(LocalizationLoader.Get("Nav.Browse", "Browse"), "Browse", typeof(ModpacksViewModel), Navigate),
            new(LocalizationLoader.Get("Nav.Downloads", "Downloads"), "Down", typeof(DownloadsViewModel), Navigate),
            new(LocalizationLoader.Get("Nav.Settings", "Settings"), "Set", typeof(SettingsViewModel), Navigate)
        ];

        _navigationService.CurrentViewModelChanged += (_, viewModel) =>
        {
            CurrentViewModel = viewModel;
            UpdateNavigationSelection(viewModel.GetType());
        };

        _authenticationService.CurrentAccountChanged += (_, account) => CurrentAccount = account;
        LocalizationLoader.LanguageChanged += OnLanguageChanged;

        // Home is intentionally not created here — CompleteStartup runs after the window paints.
        UpdateNavigationSelection(typeof(HomeViewModel));
        RefreshLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedChrome();

    private void RefreshLocalizedChrome()
    {
        if (NavigationItems.Count >= 4)
        {
            NavigationItems[0].Title = LocalizationLoader.Get("Nav.Home", "Home");
            NavigationItems[1].Title = LocalizationLoader.Get("Nav.Browse", "Browse");
            NavigationItems[2].Title = LocalizationLoader.Get("Nav.Downloads", "Downloads");
            NavigationItems[3].Title = LocalizationLoader.Get("Nav.Settings", "Settings");
        }

        OnPropertyChanged(nameof(PageDescription));
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(AccountButtonTooltip));
        OnPropertyChanged(nameof(ThemeButtonLabel));
        OnPropertyChanged(nameof(AddInstanceLabel));
        OnPropertyChanged(nameof(NewInstanceTooltip));
        OnPropertyChanged(nameof(OpeningLabel));
    }

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    public string AccountDisplayName => CurrentAccount is null
        ? LocalizationLoader.Get("Nav.SignIn", "Sign in")
        : CurrentAccount.NeedsReauthentication
            ? $"{CurrentAccount.Username} · renew"
            : CurrentAccount.Username;

    public string AccountInitials => CreateInitials(CurrentAccount?.Username ?? "?");

    public string AccountButtonTooltip => CurrentAccount is null
        ? LocalizationLoader.Get("Nav.SignInMicrosoft", "Sign in with Microsoft")
        : LocalizationLoader.Get("Nav.OpenAccount", "Open account");

    public string PageDescription => CurrentViewModel switch
    {
        HomeViewModel => LocalizationLoader.Get("Shell.Page.Home", "Pick a pack and press Play."),
        InstanceDetailViewModel => LocalizationLoader.Get("Shell.Page.Detail", "Play this pack or change its mods and settings."),
        ModpacksViewModel => LocalizationLoader.Get("Shell.Page.Browse", "Search CurseForge or Modrinth and install a pack."),
        DownloadsViewModel => LocalizationLoader.Get("Shell.Page.Downloads", "See installs and updates that are in progress."),
        AccountsViewModel => LocalizationLoader.Get("Shell.Page.Accounts", "Sign in with Microsoft to play online."),
        SettingsViewModel => LocalizationLoader.Get("Shell.Page.Settings", "Memory, Java, folders, and appearance."),
        InstanceEditorViewModel => LocalizationLoader.Get("Shell.Page.Editor", "Name, version, mods, Java, and advanced options."),
        _ => LocalizationLoader.Get("Shell.Page.Default", "Install packs, play Minecraft, and manage your library.")
    };

    public bool HasAccountHead => AccountHead is not null;

    public bool IsAccountSignedIn => CurrentAccount is not null && !CurrentAccount.NeedsReauthentication;

    public string SidebarToggleLabel => IsSidebarCollapsed ? "Expand menu" : "Collapse menu";

    public string AddInstanceLabel => IsSidebarCollapsed
        ? "+"
        : LocalizationLoader.Get("Shell.NewInstance", "New");

    public string NewInstanceTooltip =>
        LocalizationLoader.Get("Shell.NewInstanceTooltip", "Create a Vanilla or custom instance");

    public string OpeningLabel => LocalizationLoader.Get("Shell.Opening", "Opening…");

    public string ThemeButtonLabel => ThemeLabel == "Dark"
        ? LocalizationLoader.Get("Shell.Theme.LightMode", "Light mode")
        : LocalizationLoader.Get("Shell.Theme.DarkMode", "Dark mode");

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

        Dispatcher.UIThread.Post(
            () =>
            {
                if (InitializeCommand.CanExecute(null))
                {
                    InitializeCommand.Execute(null);
                }
            },
            DispatcherPriority.ApplicationIdle);
    }

    partial void OnCurrentAccountChanged(Account? value)
    {
        OnPropertyChanged(nameof(AccountDisplayName));
        OnPropertyChanged(nameof(AccountInitials));
        OnPropertyChanged(nameof(AccountButtonTooltip));
        OnPropertyChanged(nameof(IsAccountSignedIn));
        _ = LoadAccountHeadAsync(value);
    }

    private async Task LoadAccountHeadAsync(Account? account)
    {
        var loadVersion = ++_accountHeadLoadVersion;
        AccountHead = null;
        if (account is null)
        {
            return;
        }

        var imageUrl = CreateMinecraftHeadImageUrl(account);
        if (imageUrl is null)
        {
            return;
        }

        try
        {
            var image = await _remoteImageService.LoadAsync(imageUrl);
            if (loadVersion != _accountHeadLoadVersion)
            {
                return;
            }

            AccountHead = image;
        }
        catch
        {
            // Initials fallback is enough in the shell.
        }
    }

    private static string? CreateMinecraftHeadImageUrl(Account account)
    {
        if (!string.IsNullOrWhiteSpace(account.SkinImagePath)
            && Uri.TryCreate(account.SkinImagePath, UriKind.Absolute, out var skinImageUri)
            && skinImageUri.Scheme is "http" or "https")
        {
            return skinImageUri.AbsoluteUri;
        }

        var compact = account.Id?.Trim().Replace("-", string.Empty, StringComparison.Ordinal);
        if (compact is null || compact.Length != 32 || !compact.All(Uri.IsHexDigit))
        {
            return null;
        }

        return $"https://avatars.oc.tc/renders/head/{compact.ToLowerInvariant()}.png?scale=8&overlay";
    }

    private static string CreateInitials(string value)
    {
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return "?";
        }

        if (parts.Length == 1)
        {
            return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
        }

        return string.Concat(parts[0].AsSpan(0, 1), parts[1].AsSpan(0, 1)).ToUpperInvariant();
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
            LocalizationLoader.Apply(settings.Language);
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
