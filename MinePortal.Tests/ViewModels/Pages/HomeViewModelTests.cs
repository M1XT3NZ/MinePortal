using System.Reflection;
using Avalonia.Media;

namespace MinePortal.Tests.ViewModels.Pages;

public sealed class HomeViewModelTests
{
    [Fact]
    public async Task DeleteTile_WhenConfirmationIsDeclined_DoesNotDelete()
    {
        var deleteCalls = 0;
        var viewModel = CreateViewModel(confirmDeletion: false, () => deleteCalls++);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Single(viewModel.InstanceTiles);
        await viewModel.InstanceTiles[0].DeleteCommand.ExecuteAsync(null);

        Assert.Equal(0, deleteCalls);
        Assert.Single(viewModel.InstanceTiles);
    }

    [Fact]
    public async Task DeleteTile_WhenConfirmationIsAccepted_DeletesAndRefreshes()
    {
        var deleteCalls = 0;
        var viewModel = CreateViewModel(confirmDeletion: true, () => deleteCalls++);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Single(viewModel.InstanceTiles);
        await viewModel.InstanceTiles[0].DeleteCommand.ExecuteAsync(null);

        Assert.Equal(1, deleteCalls);
        Assert.Empty(viewModel.InstanceTiles);
    }

    [Fact]
    public async Task CheckAllUpdates_ReportsHowManyPacksHaveUpdates()
    {
        var pack = CreateCurseForgeInstance();
        var instances = new List<MinecraftInstance> { pack };
        var viewModel = CreateViewModel(
            confirmDeletion: true,
            () => { },
            instances,
            curseForgeHandler: (method, args) => method.Name switch
            {
                nameof(ICurseForgeService.CheckForUpdatesAsync) =>
                    Task.FromResult(MarkHasUpdate(instances, (MinecraftInstance)args![0]!)),
                _ => throw new NotSupportedException(method.Name)
            });

        await viewModel.InitializeCommand.ExecuteAsync(null);
        Assert.True(viewModel.CanCheckAllUpdates);

        await viewModel.CheckAllUpdatesCommand.ExecuteAsync(null);

        Assert.Equal("1 of 1 packs have updates.", viewModel.StatusMessage);
        Assert.True(instances[0].HasUpdate);
    }

    [Fact]
    public async Task Play_WhenCloseLauncherAfterGameStarts_ShutsDownLauncherWindow()
    {
        var windowCalls = new List<string>();
        var settings = new LauncherSettings { CloseLauncherAfterGameStarts = true };
        var viewModel = CreateViewModel(
            confirmDeletion: true,
            () => { },
            launcherSettings: settings,
            onLauncherWindowCall: windowCalls.Add);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        await viewModel.InstanceTiles[0].PlayCommand.ExecuteAsync(null);

        Assert.Equal(["Shutdown"], windowCalls);
    }

    [Fact]
    public async Task Play_WhenMinimizeWhilePlaying_MinimizesLauncherWindow()
    {
        var windowCalls = new List<string>();
        var settings = new LauncherSettings { MinimizeLauncherWhilePlaying = true };
        var viewModel = CreateViewModel(
            confirmDeletion: true,
            () => { },
            launcherSettings: settings,
            onLauncherWindowCall: windowCalls.Add);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        await viewModel.InstanceTiles[0].PlayCommand.ExecuteAsync(null);

        Assert.Equal(["Minimize"], windowCalls);
    }

    private static MinecraftInstance MarkHasUpdate(List<MinecraftInstance> instances, MinecraftInstance source)
    {
        var updated = source with { HasUpdate = true };
        var index = instances.FindIndex(candidate => candidate.Id == source.Id);
        if (index >= 0)
        {
            instances[index] = updated;
        }

        return updated;
    }

    private static HomeViewModel CreateViewModel(
        bool confirmDeletion,
        Action onDelete,
        List<MinecraftInstance>? seedInstances = null,
        Func<MethodInfo, object?[]?, object?>? curseForgeHandler = null,
        LauncherSettings? launcherSettings = null,
        Action<string>? onLauncherWindowCall = null)
    {
        var instances = seedInstances ?? [CreateInstance()];
        var settings = launcherSettings ?? new LauncherSettings();

        var instanceService = CreateProxy<IInstanceService>((method, args) => method.Name switch
        {
            nameof(IInstanceService.DeleteInstanceAsync) => DeleteAsync(),
            nameof(IInstanceService.GetInstancesAsync) => Task.FromResult<IReadOnlyList<MinecraftInstance>>(instances.ToList()),
            nameof(IInstanceService.SetInstanceUpdateStateAsync) => SetUpdate((string)args![0]!, (bool)args[1]!),
            _ => throw new NotSupportedException(method.Name)
        });

        var confirmationService = CreateProxy<IConfirmationDialogService>((method, _) => method.Name switch
        {
            nameof(IConfirmationDialogService.ConfirmInstanceDeletionAsync) => Task.FromResult(confirmDeletion),
            nameof(IConfirmationDialogService.ConfirmActionAsync) => Task.FromResult(true),
            _ => throw new NotSupportedException(method.Name)
        });

        var authenticationService = CreateProxy<IAuthenticationService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(IAuthenticationService.CurrentAccountChanged)}"
                or $"remove_{nameof(IAuthenticationService.CurrentAccountChanged)}")
            {
                return null;
            }

            return method.Name switch
            {
                nameof(IAuthenticationService.GetCurrentAccountAsync) => Task.FromResult<Account?>(null),
                $"get_{nameof(IAuthenticationService.CurrentAccount)}" => null,
                _ => throw new NotSupportedException(method.Name)
            };
        });

        var remoteImageService = CreateProxy<IRemoteImageService>((method, _) => method.Name switch
        {
            nameof(IRemoteImageService.LoadAsync) => Task.FromResult<IImage?>(null),
            _ => throw new NotSupportedException(method.Name)
        });

        var launcherService = CreateProxy<ILauncherService>((method, args) =>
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

        var curseForge = curseForgeHandler is null
            ? Unused<ICurseForgeService>()
            : CreateProxy<ICurseForgeService>(curseForgeHandler);

        var iconCache = CreateProxy<IInstanceIconCacheService>((method, _) => method.Name switch
        {
            nameof(IInstanceIconCacheService.EnsureCachedAsync) => Task.FromResult<string?>(null),
            _ => throw new NotSupportedException(method.Name)
        });

        var settingsService = CreateProxy<ISettingsService>((method, _) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(settings),
            nameof(ISettingsService.SaveAsync) => Task.CompletedTask,
            _ => throw new NotSupportedException(method.Name)
        });

        var launcherWindowService = onLauncherWindowCall is null
            ? Unused<ILauncherWindowService>()
            : CreateProxy<ILauncherWindowService>((method, _) =>
            {
                onLauncherWindowCall(method.Name);
                return null;
            });

        return new HomeViewModel(
            instanceService,
            new Lazy<ILauncherService>(() => launcherService),
            settingsService,
            authenticationService,
            Unused<INavigationService>(),
            Unused<ILaunchLogService>(),
            new Lazy<IJavaRuntimeInstaller>(Unused<IJavaRuntimeInstaller>),
            new Lazy<IInstanceImportExportService>(Unused<IInstanceImportExportService>),
            Unused<IFilePickerService>(),
            new Lazy<ICurseForgeService>(() => curseForge),
            new Lazy<IModrinthService>(Unused<IModrinthService>),
            new Lazy<IModLoaderPreparationService>(Unused<IModLoaderPreparationService>),
            confirmationService,
            remoteImageService,
            iconCache,
            launcherWindowService);

        Task DeleteAsync()
        {
            onDelete();
            instances.Clear();
            return Task.CompletedTask;
        }

        Task<MinecraftInstance> SetUpdate(string id, bool hasUpdate)
        {
            var index = instances.FindIndex(candidate => candidate.Id == id);
            if (index < 0)
            {
                throw new InvalidOperationException(id);
            }

            instances[index] = instances[index] with { HasUpdate = hasUpdate };
            return Task.FromResult(instances[index]);
        }
    }

    private static MinecraftInstance CreateInstance() => new(
        "test",
        "Test instance",
        InstanceType.Vanilla,
        "1.21.8",
        null,
        null,
        null,
        0,
        true,
        false);

    private static MinecraftInstance CreateCurseForgeInstance() => new(
        "cf-test",
        "CF Pack",
        InstanceType.CurseForge,
        "1.21.1",
        "neoforge-21.1.1",
        null,
        null,
        0,
        true,
        false)
    {
        CurseForgeProjectId = 1,
        CurseForgeFileId = 10
    };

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
