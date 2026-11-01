using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using MinePortal.Helpers;

namespace MinePortal;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    public override void Initialize()
    {
        if (Program.IsStartupTraceEnabled())
        {
            StartupTrace.Mark("App.Initialize begin");
        }

        AvaloniaXamlLoader.Load(this);

        if (Program.IsStartupTraceEnabled())
        {
            StartupTrace.Mark("App.Initialize XAML loaded");
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (Program.IsStartupTraceEnabled())
        {
            StartupTrace.Mark("FrameworkInitialization begin");
        }

        _serviceProvider = ConfigureServices();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var updateService = _serviceProvider.GetRequiredService<ILauncherUpdateService>();
            updateService.ShutdownRequested += (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                    {
                        lifetime.Shutdown();
                    }
                });
            };

            // Resolve only the shell VM here — do not create Home / CmlLib / marketplace
            // services before the window can paint.
            var mainWindowViewModel = _serviceProvider.GetRequiredService<MainWindowViewModel>();
            var mainWindow = new MainWindow
            {
                DataContext = mainWindowViewModel,
            };

            mainWindow.Opened += (_, _) =>
            {
                if (Program.IsStartupTraceEnabled())
                {
                    StartupTrace.Mark("MainWindow.Opened");
                }

                // Cold-start: paint chrome, then Home. Plugins wait until the UI thread is idle
                // so ALC scanning cannot stall the first frame or the Home navigation post.
                Dispatcher.UIThread.Post(
                    mainWindowViewModel.CompleteStartup,
                    DispatcherPriority.Background);

                Dispatcher.UIThread.Post(
                    () => _ = LoadPluginsAtStartupAsync(_serviceProvider),
                    DispatcherPriority.ContextIdle);
            };

            desktop.MainWindow = mainWindow;

            if (Program.IsStartupTraceEnabled())
            {
                StartupTrace.Mark("MainWindow assigned");
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task LoadPluginsAtStartupAsync(IServiceProvider services)
    {
        try
        {
            var plugins = services.GetRequiredService<IPluginService>();
            await plugins.LoadPluginsAsync();
        }
        catch
        {
            // Plugin startup is best-effort; Settings can reload.
        }
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();
        var useMocks = string.Equals(
            Environment.GetEnvironmentVariable("MINEPORTAL_USE_MOCK_SERVICES"),
            "1",
            StringComparison.Ordinal);

        services.AddSingleton<IAppDataPaths, AppDataPaths>();
        services.AddSingleton<IJsonFileStore, JsonFileStore>();
        services.AddSingleton(_ =>
        {
            var httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(2)
            };
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"MinePortal/{Constants.ApplicationVersion}");
            return httpClient;
        });
        services.AddSingleton<CmlibMinecraftLauncherService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IMinecraftService>(provider => provider.GetRequiredService<CmlibMinecraftLauncherService>());
        services.AddSingleton<IJavaRuntimeInstaller>(provider => provider.GetRequiredService<CmlibMinecraftLauncherService>());
        services.AddSingleton<ICurseForgeService, CurseForgeService>();
        services.AddSingleton<IModrinthService, ModrinthService>();
        services.AddSingleton<ISecureTokenStore, SecureTokenStore>();
        if (useMocks)
        {
            services.AddSingleton<IAuthenticationService, AuthenticationService>();
        }
        else
        {
            services.AddSingleton<IAuthenticationService, CmlibMicrosoftAuthenticationService>();
        }

        services.AddSingleton<ILauncherService>(provider => provider.GetRequiredService<CmlibMinecraftLauncherService>());
        services.AddSingleton<IModLoaderPreparationService>(provider => provider.GetRequiredService<CmlibMinecraftLauncherService>());
        services.AddSingleton<IJavaCompatibilityService>(provider => provider.GetRequiredService<CmlibMinecraftLauncherService>());
        services.AddSingleton<IJavaService, JavaDiscoveryService>();
        services.AddSingleton<IFilePickerService, AvaloniaFilePickerService>();
        services.AddSingleton<IConfirmationDialogService, ConfirmationDialogService>();
        services.AddSingleton<IModpackInstallDialogService, ModpackInstallDialogService>();
        services.AddSingleton<IRemoteImageService, RemoteImageService>();
        services.AddSingleton<IInstanceIconCacheService, InstanceIconCacheService>();
        services.AddSingleton<DownloadService>();
        services.AddSingleton<IDownloadService>(provider => provider.GetRequiredService<DownloadService>());
        services.AddSingleton<ILauncherDownloadReporter>(provider => provider.GetRequiredService<DownloadService>());
        services.AddSingleton<ILaunchLogService, LaunchLogService>();
        services.AddSingleton<IInstanceService, InstanceService>();
        services.AddSingleton<IInstanceImportExportService, InstanceImportExportService>();
        services.AddSingleton<IInstanceContentService, InstanceContentService>();
        services.AddSingleton<IInstanceScreenshotService, InstanceScreenshotService>();
        services.AddSingleton<IInstanceServerListService, InstanceServerListService>();
        services.AddSingleton<ILauncherUpdateService, LauncherUpdateService>();
        services.AddSingleton<IPluginService, PluginService>();
        services.AddSingleton<ISettingsService, SettingsService>();

        services.AddSingleton<MainWindowViewModel>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<InstanceDetailViewModel>();
        services.AddTransient<InstanceEditorViewModel>();
        services.AddTransient<ModpacksViewModel>();
        services.AddTransient<DownloadsViewModel>();
        services.AddTransient<AccountsViewModel>();
        services.AddTransient<SettingsViewModel>();

        // MS.DI does not auto-wrap Lazy<T>; register factories used by HomeViewModel.
        services.AddTransient(provider => new Lazy<ILauncherService>(provider.GetRequiredService<ILauncherService>));
        services.AddTransient(provider => new Lazy<IJavaRuntimeInstaller>(provider.GetRequiredService<IJavaRuntimeInstaller>));
        services.AddTransient(provider => new Lazy<IModLoaderPreparationService>(provider.GetRequiredService<IModLoaderPreparationService>));
        services.AddTransient(provider => new Lazy<ICurseForgeService>(provider.GetRequiredService<ICurseForgeService>));
        services.AddTransient(provider => new Lazy<IModrinthService>(provider.GetRequiredService<IModrinthService>));
        services.AddTransient(provider => new Lazy<IInstanceImportExportService>(provider.GetRequiredService<IInstanceImportExportService>));

        return services.BuildServiceProvider();
    }
}
