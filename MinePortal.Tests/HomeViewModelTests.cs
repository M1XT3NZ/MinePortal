using System.Reflection;
using Avalonia.Media;
using MinePortal.Models;
using MinePortal.Services;
using MinePortal.ViewModels;

namespace MinePortal.Tests;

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

    private static HomeViewModel CreateViewModel(bool confirmDeletion, Action onDelete)
    {
        var instances = new List<MinecraftInstance> { CreateInstance() };

        var instanceService = CreateProxy<IInstanceService>((method, _) => method.Name switch
        {
            nameof(IInstanceService.DeleteInstanceAsync) => DeleteAsync(),
            nameof(IInstanceService.GetInstancesAsync) => Task.FromResult<IReadOnlyList<MinecraftInstance>>(instances.ToList()),
            _ => throw new NotSupportedException(method.Name)
        });

        var confirmationService = CreateProxy<IConfirmationDialogService>((method, _) => method.Name switch
        {
            nameof(IConfirmationDialogService.ConfirmInstanceDeletionAsync) => Task.FromResult(confirmDeletion),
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

        var launcherService = CreateProxy<ILauncherService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(ILauncherService.LaunchProcessExited)}"
                or $"remove_{nameof(ILauncherService.LaunchProcessExited)}")
            {
                return null;
            }

            throw new NotSupportedException(method.Name);
        });

        return new HomeViewModel(
            instanceService,
            new Lazy<ILauncherService>(() => launcherService),
            Unused<ISettingsService>(),
            authenticationService,
            Unused<INavigationService>(),
            Unused<ILaunchLogService>(),
            new Lazy<IJavaRuntimeInstaller>(Unused<IJavaRuntimeInstaller>),
            new Lazy<IInstanceImportExportService>(Unused<IInstanceImportExportService>),
            Unused<IFilePickerService>(),
            new Lazy<ICurseForgeService>(Unused<ICurseForgeService>),
            new Lazy<IModrinthService>(Unused<IModrinthService>),
            new Lazy<IModLoaderPreparationService>(Unused<IModLoaderPreparationService>),
            confirmationService,
            remoteImageService,
            Unused<IInstanceIconCacheService>());

        Task DeleteAsync()
        {
            onDelete();
            instances.Clear();
            return Task.CompletedTask;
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
