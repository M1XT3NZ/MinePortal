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

    [Fact]
    public async Task ChangingProvider_SearchesModrinthAndUpdatesFilterSummary()
    {
        var modrinthSearchCount = 0;
        var viewModel = CreateViewModel(onModrinthSearch: () => modrinthSearchCount++);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        viewModel.SelectedProvider = "Modrinth";
        await Task.Delay(500);

        Assert.True(modrinthSearchCount >= 1);
        Assert.Equal("Modrinth", viewModel.SelectedProvider);
        Assert.StartsWith("Modrinth", viewModel.ActiveFiltersSummary, StringComparison.Ordinal);
        Assert.False(viewModel.IsCurseForgeProvider);
    }

    [Fact]
    public async Task SearchQuery_AfterDebounce_PassesQueryToProviderSearch()
    {
        string? capturedQuery = null;
        var viewModel = CreateViewModel(onCurseForgeSearch: (query, _, _, _, _, _) => capturedQuery = query);
        await viewModel.InitializeCommand.ExecuteAsync(null);
        capturedQuery = null;

        viewModel.SearchQuery = "sky factory";
        await Task.Delay(500);

        Assert.Equal("sky factory", capturedQuery);
    }

    private static ModpacksViewModel CreateViewModel(
        Action? onModrinthSearch = null,
        Action<string, string, int, int, string?, string?>? onCurseForgeSearch = null)
    {
        var curseForge = CreateProxy<ICurseForgeService>((method, args) => method.Name switch
        {
            nameof(ICurseForgeService.GetModpackCategoriesAsync) =>
                Task.FromResult<IReadOnlyList<string>>(["Tech"]),
            nameof(ICurseForgeService.SearchModpacksAsync) =>
                SearchCurseForge(args),
            _ => throw new NotSupportedException(method.Name)
        });

        Task<IReadOnlyList<Modpack>> SearchCurseForge(object?[]? invokeArgs)
        {
            onCurseForgeSearch?.Invoke(
                (string)invokeArgs![0]!,
                (string)invokeArgs[1]!,
                (int)invokeArgs[2]!,
                (int)invokeArgs[3]!,
                invokeArgs[4] as string,
                invokeArgs[5] as string);
            return Task.FromResult<IReadOnlyList<Modpack>>([]);
        }

        var modrinth = CreateProxy<IModrinthService>((method, _) => method.Name switch
        {
            nameof(IModrinthService.GetModpackCategoriesAsync) =>
                Task.FromResult<IReadOnlyList<string>>(["Tech"]),
            nameof(IModrinthService.SearchModpacksAsync) =>
                Task.FromResult<IReadOnlyList<Modpack>>(SearchModrinth()),
            _ => throw new NotSupportedException(method.Name)
        });

        IReadOnlyList<Modpack> SearchModrinth()
        {
            onModrinthSearch?.Invoke();
            return [];
        }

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
            modrinth,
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
