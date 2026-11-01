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

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private InstanceDetailViewModel CreateViewModel(MinecraftInstance instance)
    {
        var instanceService = CreateProxy<IInstanceService>((method, _) => method.Name switch
        {
            nameof(IInstanceService.GetInstancesAsync) =>
                Task.FromResult<IReadOnlyList<MinecraftInstance>>([instance]),
            _ => throw new NotSupportedException(method.Name)
        });

        var launcher = CreateProxy<ILauncherService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(ILauncherService.LaunchProcessExited)}"
                or $"remove_{nameof(ILauncherService.LaunchProcessExited)}")
            {
                return null;
            }

            throw new NotSupportedException(method.Name);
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
            $"get_{nameof(IAppDataPaths.PluginsDirectory)}" => Path.Combine(_tempDirectory, "plugins"),
            $"get_{nameof(IAppDataPaths.IconsDirectory)}" => Path.Combine(_tempDirectory, "cache", "icons"),
            _ => throw new NotSupportedException(method.Name)
        });

        return new InstanceDetailViewModel(
            instanceService,
            launcher,
            Unused<ISettingsService>(),
            Unused<ILaunchLogService>(),
            Unused<IJavaRuntimeInstaller>(),
            Unused<ICurseForgeService>(),
            Unused<IModrinthService>(),
            Unused<IModLoaderPreparationService>(),
            Unused<IConfirmationDialogService>(),
            Unused<INavigationService>(),
            remoteImage,
            Unused<IInstanceContentService>(),
            Unused<IInstanceScreenshotService>(),
            Unused<IInstanceServerListService>(),
            paths);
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
