using System.Reflection;
using Avalonia.Media;
using MinePortal.Helpers;

namespace MinePortal.Tests.ViewModels.Pages;

public sealed class InstanceDetailViewModelTests : IDisposable
{
    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Initialize_LoadsVanillaInstanceOverview()
    {
        Directory.CreateDirectory(_tempDirectory);
        var instance = new MinecraftInstance(
            "test-instance",
            "Test instance",
            InstanceType.Vanilla,
            "1.21.8",
            null,
            null,
            DateTimeOffset.Now.AddDays(-1),
            0,
            true,
            false)
        {
            GameDirectory = Path.Combine(_tempDirectory, "game")
        };
        Directory.CreateDirectory(instance.GameDirectory);

        var viewModel = CreateViewModel(instance);
        viewModel.OpenForInstance(instance.Id);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("Test instance", viewModel.PageTitle);
        Assert.Equal("Ready.", viewModel.StatusMessage);
        Assert.Same(instance, viewModel.Instance);
        Assert.False(viewModel.HasError);
        Assert.True(viewModel.IsOverviewTab);
        viewModel.Dispose();
    }

    [Fact]
    public async Task ScreenshotLightbox_OpensAndNavigatesBetweenItems()
    {
        Directory.CreateDirectory(_tempDirectory);
        var instance = CreateTestInstance();
        Directory.CreateDirectory(instance.GameDirectory);
        var firstPath = Path.Combine(_tempDirectory, "a.png");
        var secondPath = Path.Combine(_tempDirectory, "b.png");
        await File.WriteAllBytesAsync(firstPath, [0x89, 0x50, 0x4E, 0x47]);
        await File.WriteAllBytesAsync(secondPath, [0x89, 0x50, 0x4E, 0x47]);

        var viewModel = CreateViewModel(instance);
        viewModel.OpenForInstance(instance.Id);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        var first = new ScreenshotItemViewModel(new InstanceScreenshot(firstPath, "a.png", DateTimeOffset.UtcNow, 12));
        var second = new ScreenshotItemViewModel(new InstanceScreenshot(secondPath, "b.png", DateTimeOffset.UtcNow, 34));
        viewModel.Screenshots.Add(first);
        viewModel.Screenshots.Add(second);

        await viewModel.OpenScreenshotLightboxCommand.ExecuteAsync(first);

        Assert.True(viewModel.IsScreenshotLightboxOpen);
        Assert.Same(first, viewModel.LightboxScreenshot);
        Assert.True(viewModel.CanNavigateLightboxNext);
        Assert.False(viewModel.CanNavigateLightboxPrevious);

        await viewModel.LightboxNextCommand.ExecuteAsync(null);
        Assert.Same(second, viewModel.LightboxScreenshot);

        await viewModel.LightboxPreviousCommand.ExecuteAsync(null);
        Assert.Same(first, viewModel.LightboxScreenshot);

        viewModel.CloseScreenshotLightboxCommand.Execute(null);
        Assert.False(viewModel.IsScreenshotLightboxOpen);
        Assert.Null(viewModel.LightboxScreenshot);
        viewModel.Dispose();
    }

    [Fact]
    public async Task Play_WhenCloseLauncherAfterGameStarts_ShutsDownLauncherWindow()
    {
        Directory.CreateDirectory(_tempDirectory);
        var instance = CreateTestInstance();
        Directory.CreateDirectory(instance.GameDirectory);
        var windowCalls = new List<string>();
        var settings = new LauncherSettings { CloseLauncherAfterGameStarts = true };
        var viewModel = CreateViewModel(
            instance,
            launcherSettings: settings,
            onLauncherWindowCall: windowCalls.Add);
        viewModel.OpenForInstance(instance.Id);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        await viewModel.PlayCommand.ExecuteAsync(null);

        Assert.Equal(["Shutdown"], windowCalls);
        viewModel.Dispose();
    }

    [Fact]
    public async Task Play_WhenMinimizeWhilePlaying_MinimizesLauncherWindow()
    {
        Directory.CreateDirectory(_tempDirectory);
        var instance = CreateTestInstance();
        Directory.CreateDirectory(instance.GameDirectory);
        var windowCalls = new List<string>();
        var settings = new LauncherSettings { MinimizeLauncherWhilePlaying = true };
        var viewModel = CreateViewModel(
            instance,
            launcherSettings: settings,
            onLauncherWindowCall: windowCalls.Add);
        viewModel.OpenForInstance(instance.Id);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        await viewModel.PlayCommand.ExecuteAsync(null);

        Assert.Equal(["Minimize"], windowCalls);
        viewModel.Dispose();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private MinecraftInstance CreateTestInstance() => new(
        "test-instance",
        "Test instance",
        InstanceType.Vanilla,
        "1.21.8",
        null,
        null,
        DateTimeOffset.Now.AddDays(-1),
        0,
        true,
        false)
    {
        GameDirectory = Path.Combine(_tempDirectory, "game")
    };

    private InstanceDetailViewModel CreateViewModel(
        MinecraftInstance instance,
        LauncherSettings? launcherSettings = null,
        Action<string>? onLauncherWindowCall = null,
        Func<MethodInfo, object?[]?, object?>? screenshotHandler = null)
    {
        var settings = launcherSettings ?? new LauncherSettings();

        var instanceService = CreateProxy<IInstanceService>((method, _) => method.Name switch
        {
            nameof(IInstanceService.GetInstancesAsync) =>
                Task.FromResult<IReadOnlyList<MinecraftInstance>>([instance]),
            _ => throw new NotSupportedException(method.Name)
        });

        var launcher = CreateProxy<ILauncherService>((method, args) =>
        {
            if (method.Name is $"add_{nameof(ILauncherService.LaunchProcessExited)}"
                or $"remove_{nameof(ILauncherService.LaunchProcessExited)}")
            {
                return null;
            }

            return method.Name switch
            {
                nameof(ILauncherService.LaunchAsync) => Task.CompletedTask,
                _ => throw new NotSupportedException(method.Name)
            };
        });

        var remoteImage = CreateProxy<IRemoteImageService>((method, _) => method.Name switch
        {
            nameof(IRemoteImageService.LoadAsync) => Task.FromResult<IImage?>(null),
            _ => throw new NotSupportedException(method.Name)
        });

        var paths = CreateProxy<IAppDataPaths>((method, _) => method.Name switch
        {
            $"get_{nameof(IAppDataPaths.RootDirectory)}" => _tempDirectory,
            $"get_{nameof(IAppDataPaths.ConfigDirectory)}" => Path.Combine(_tempDirectory, "config"),
            $"get_{nameof(IAppDataPaths.InstancesDirectory)}" => Path.Combine(_tempDirectory, "instances"),
            $"get_{nameof(IAppDataPaths.MinecraftDirectory)}" => Path.Combine(_tempDirectory, "minecraft"),
            $"get_{nameof(IAppDataPaths.SettingsFilePath)}" => Path.Combine(_tempDirectory, "config", "settings.json"),
            $"get_{nameof(IAppDataPaths.InstancesFilePath)}" => Path.Combine(_tempDirectory, "instances", "instances.json"),
            $"get_{nameof(IAppDataPaths.AccountsFilePath)}" => Path.Combine(_tempDirectory, "config", "accounts.json"),
            $"get_{nameof(IAppDataPaths.DownloadHistoryFilePath)}" => Path.Combine(_tempDirectory, "config", "download-history.json"),
            $"get_{nameof(IAppDataPaths.IconsDirectory)}" => Path.Combine(_tempDirectory, "cache", "icons"),
            _ => throw new NotSupportedException(method.Name)
        });

        var settingsService = CreateProxy<ISettingsService>((method, _) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(settings),
            nameof(ISettingsService.SaveAsync) => Task.CompletedTask,
            _ => throw new NotSupportedException(method.Name)
        });

        var screenshotService = screenshotHandler is null
            ? Unused<IInstanceScreenshotService>()
            : CreateProxy<IInstanceScreenshotService>(screenshotHandler);

        var launcherWindowService = onLauncherWindowCall is null
            ? Unused<ILauncherWindowService>()
            : CreateProxy<ILauncherWindowService>((method, _) =>
            {
                onLauncherWindowCall(method.Name);
                return null;
            });

        return new InstanceDetailViewModel(
            instanceService,
            launcher,
            settingsService,
            Unused<ILaunchLogService>(),
            Unused<IJavaRuntimeInstaller>(),
            Unused<ICurseForgeService>(),
            Unused<IModrinthService>(),
            Unused<IModLoaderPreparationService>(),
            Unused<IConfirmationDialogService>(),
            Unused<INavigationService>(),
            remoteImage,
            Unused<IInstanceContentService>(),
            screenshotService,
            Unused<IInstanceServerListService>(),
            paths,
            launcherWindowService);
    }

    private static T Unused<T>() where T : class =>
        CreateProxy<T>((method, _) => throw new NotSupportedException(method.Name));

    private static T CreateProxy<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, TestDispatchProxy>();
        ((TestDispatchProxy)(object)proxy).Handler = handler;
        return proxy;
    }

    private class TestDispatchProxy : DispatchProxy
    {
        public required Func<MethodInfo, object?[]?, object?> Handler { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            Handler(targetMethod ?? throw new InvalidOperationException("Proxy method metadata was unavailable."), args);
    }
}
