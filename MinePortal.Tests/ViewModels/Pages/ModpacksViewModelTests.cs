using System.Reflection;
using Avalonia.Media;

namespace MinePortal.Tests.ViewModels.Pages;

public sealed class ModpacksViewModelTests
{
    [Fact]
    public async Task Initialize_LoadsDiscoverSearchWithoutThrowing()
    {
        var viewModel = CreateViewModel();

        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("CurseForge", viewModel.SelectedProvider);
        Assert.False(viewModel.IsSearching);
        Assert.False(viewModel.HasError);
        Assert.Contains("modpack", viewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static ModpacksViewModel CreateViewModel()
    {
        var curseForge = CreateProxy<ICurseForgeService>((method, _) => method.Name switch
        {
            nameof(ICurseForgeService.GetModpackCategoriesAsync) =>
                Task.FromResult<IReadOnlyList<string>>(["Tech"]),
            nameof(ICurseForgeService.SearchModpacksAsync) =>
                Task.FromResult<IReadOnlyList<Modpack>>([]),
            _ => throw new NotSupportedException(method.Name)
        });

        var settingsService = CreateProxy<ISettingsService>((method, _) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(new LauncherSettings()),
            nameof(ISettingsService.SaveAsync) => Task.CompletedTask,
            _ => throw new NotSupportedException(method.Name)
        });

        var remoteImage = CreateProxy<IRemoteImageService>((method, _) => method.Name switch
        {
            nameof(IRemoteImageService.LoadAsync) => Task.FromResult<IImage?>(null),
            _ => throw new NotSupportedException(method.Name)
        });

        var minecraft = CreateProxy<IMinecraftService>((method, _) => method.Name switch
        {
            nameof(IMinecraftService.GetAvailableVersionsAsync) =>
                Task.FromResult<IReadOnlyList<MinecraftVersion>>([]),
            _ => throw new NotSupportedException(method.Name)
        });

        return new ModpacksViewModel(
            curseForge,
            Unused<IModrinthService>(),
            remoteImage,
            settingsService,
            Unused<IModpackInstallDialogService>(),
            Unused<INavigationService>(),
            minecraft);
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
