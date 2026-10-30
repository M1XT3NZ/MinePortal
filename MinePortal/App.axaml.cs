using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using MinePortal.Helpers;
using MinePortal.Services;
using MinePortal.ViewModels;
using MinePortal.Views;

namespace MinePortal;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _serviceProvider = ConfigureServices();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow
            {
                DataContext = _serviceProvider.GetRequiredService<MainWindowViewModel>(),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static ServiceProvider ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddSingleton<IAppDataPaths, AppDataPaths>();
        services.AddSingleton<IJsonFileStore, JsonFileStore>();
        services.AddSingleton(_ =>
        {
            var httpClient = new HttpClient();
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
        services.AddSingleton<IAuthenticationService, CmlibMicrosoftAuthenticationService>();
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

        return services.BuildServiceProvider();
    }
}
