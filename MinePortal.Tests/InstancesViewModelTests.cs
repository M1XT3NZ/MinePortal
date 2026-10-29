using System.Reflection;
using MinePortal.Models;
using MinePortal.Services;
using MinePortal.ViewModels;

namespace MinePortal.Tests;

public sealed class InstancesViewModelTests
{
    [Fact]
    public async Task DeleteAsync_WhenConfirmationIsDeclined_DoesNotDelete()
    {
        var deleteCalls = 0;
        var viewModel = CreateViewModel(confirmDeletion: false, () => deleteCalls++);
        viewModel.SelectedInstance = CreateInstance();

        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(0, deleteCalls);
        Assert.NotNull(viewModel.SelectedInstance);
    }

    [Fact]
    public async Task DeleteAsync_WhenConfirmationIsAccepted_DeletesAndRefreshes()
    {
        var deleteCalls = 0;
        var viewModel = CreateViewModel(confirmDeletion: true, () => deleteCalls++);
        viewModel.SelectedInstance = CreateInstance();

        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(1, deleteCalls);
        Assert.Null(viewModel.SelectedInstance);
    }

    private static InstancesViewModel CreateViewModel(bool confirmDeletion, Action onDelete)
    {
        var instanceService = CreateProxy<IInstanceService>((method, _) => method.Name switch
        {
            nameof(IInstanceService.DeleteInstanceAsync) => DeleteAsync(),
            nameof(IInstanceService.GetInstancesAsync) => Task.FromResult<IReadOnlyList<MinecraftInstance>>([]),
            _ => throw new NotSupportedException(method.Name)
        });

        var confirmationService = CreateProxy<IConfirmationDialogService>((method, _) => method.Name switch
        {
            nameof(IConfirmationDialogService.ConfirmInstanceDeletionAsync) => Task.FromResult(confirmDeletion),
            _ => throw new NotSupportedException(method.Name)
        });

        return new InstancesViewModel(
            instanceService,
            Unused<IInstanceImportExportService>(),
            Unused<IFilePickerService>(),
            Unused<ICurseForgeService>(),
            Unused<IModLoaderPreparationService>(),
            Unused<ISettingsService>(),
            confirmationService,
            Unused<INavigationService>());

        Task DeleteAsync()
        {
            onDelete();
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
