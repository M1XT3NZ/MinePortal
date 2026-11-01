using System.Reflection;
using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;
using MinePortal.ViewModels;

namespace MinePortal.Tests;

public sealed class InstanceEditorViewModelTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        "MinePortal.Tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task InitializeAsync_LoadsOverviewAndContentForAnExistingInstance()
    {
        var instance = CreateInstance();
        var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "alpha.jar"), "mod");

        var viewModel = CreateViewModel(instance);

        viewModel.OpenForEdit(instance.Id);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsCreateMode);
        Assert.Equal("Test instance", viewModel.InstanceName);
        Assert.True(viewModel.IsOverviewSection);
        Assert.Equal(1, viewModel.EnabledModCount);
        Assert.Empty(viewModel.Mods);
        Assert.False(viewModel.HasError);

        await viewModel.SelectSectionCommand.ExecuteAsync("Content");

        Assert.True(viewModel.IsContentSection);
        Assert.Single(viewModel.Mods);

        await viewModel.SelectSectionCommand.ExecuteAsync("Java");

        Assert.True(viewModel.IsJavaSection);
        Assert.NotEmpty(viewModel.JavaChoices);
    }

    [Fact]
    public async Task InitializeAsync_PopulatesCreateDefaults()
    {
        var viewModel = CreateViewModel(CreateInstance());

        viewModel.OpenForCreate();
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsCreateMode);
        Assert.False(viewModel.IsEditingExistingInstance);
        Assert.Equal("New Vanilla Instance", viewModel.InstanceName);
        Assert.Equal(InstanceType.Vanilla, viewModel.SelectedLoaderKindChoice?.Type);
        Assert.NotNull(viewModel.SelectedMinecraftVersion);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task SaveCommand_StaysEnabledForModpackAfterJavaChangeWithoutLoadingVersions()
    {
        var instance = CreateInstance() with
        {
            Type = InstanceType.CurseForge,
            CurseForgeProjectId = 925200,
            CurseForgeFileId = 111,
            JavaExecutablePath = string.Empty
        };
        var viewModel = CreateViewModel(instance);

        viewModel.OpenForEdit(instance.Id);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsModpackInstance);
        Assert.Null(viewModel.SelectedModpackVersion);
        Assert.True(viewModel.SaveCommand.CanExecute(null));

        await viewModel.SelectSectionCommand.ExecuteAsync("Java");
        var customJava = viewModel.JavaChoices.First(choice => !string.IsNullOrWhiteSpace(choice.Path));
        viewModel.SelectedJavaChoice = customJava;

        Assert.Equal(customJava.Path, viewModel.JavaExecutablePath);
        Assert.True(viewModel.HasUnsavedChanges);
        Assert.True(viewModel.SaveCommand.CanExecute(null));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private InstanceEditorViewModel CreateViewModel(MinecraftInstance instance)
    {
        var instanceService = CreateProxy<IInstanceService>((method, _) => method.Name switch
        {
            nameof(IInstanceService.GetInstancesAsync) =>
                Task.FromResult<IReadOnlyList<MinecraftInstance>>([instance]),
            _ => throw new NotSupportedException(method.Name)
        });

        var minecraftService = CreateProxy<IMinecraftService>((method, _) => method.Name switch
        {
            nameof(IMinecraftService.GetAvailableVersionsAsync) =>
                Task.FromResult<IReadOnlyList<MinecraftVersion>>(
                [
                    new MinecraftVersion("1.21.8", MinecraftReleaseType.Release, DateTimeOffset.Now, false, true)
                ]),
            _ => throw new NotSupportedException(method.Name)
        });

        var settingsService = CreateProxy<ISettingsService>((method, _) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(new LauncherSettings()),
            _ => throw new NotSupportedException(method.Name)
        });

        var javaService = CreateProxy<IJavaService>((method, _) => method.Name switch
        {
            nameof(IJavaService.FindInstallationsAsync) =>
                Task.FromResult<IReadOnlyList<JavaInstallation>>(
                [
                    new JavaInstallation("/java/bin/java", "21.0.1", 21, false, true)
                ]),
            nameof(IJavaService.ProbeInstallationAsync) =>
                Task.FromResult<JavaInstallation?>(new JavaInstallation("/java/bin/java", "21.0.1", 21, false, true)),
            _ => throw new NotSupportedException(method.Name)
        });

        var javaCompatibility = CreateProxy<IJavaCompatibilityService>((method, _) => method.Name switch
        {
            nameof(IJavaCompatibilityService.CheckAsync) =>
                Task.FromResult(new JavaCompatibilityResult(true, "1.21.8", 21, 21, "/java/bin/java", "OK")),
            _ => throw new NotSupportedException(method.Name)
        });

        var javaInstaller = CreateProxy<IJavaRuntimeInstaller>((method, _) => method.Name switch
        {
            nameof(IJavaRuntimeInstaller.InstallRuntimeForVersionAsync) => Task.CompletedTask,
            nameof(IJavaRuntimeInstaller.InstallRecommendedRuntimeAsync) => Task.CompletedTask,
            _ => throw new NotSupportedException(method.Name)
        });

        return new InstanceEditorViewModel(
            instanceService,
            minecraftService,
            Unused<ICurseForgeService>(),
            Unused<IModrinthService>(),
            Unused<IModLoaderPreparationService>(),
            settingsService,
            Unused<IFilePickerService>(),
            javaService,
            javaCompatibility,
            javaInstaller,
            new InstanceContentService(new TestAppDataPaths(_tempDirectory)),
            Unused<IConfirmationDialogService>(),
            Unused<INavigationService>(),
            new TestAppDataPaths(_tempDirectory));
    }

    private MinecraftInstance CreateInstance()
    {
        return new MinecraftInstance(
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
            GameDirectory = Path.Combine(_tempDirectory, "instance")
        };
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

    private sealed class TestAppDataPaths(string rootDirectory) : IAppDataPaths
    {
        public string RootDirectory { get; } = rootDirectory;

        public string ConfigDirectory { get; } = Path.Combine(rootDirectory, "config");

        public string InstancesDirectory { get; } = Path.Combine(rootDirectory, "instances");

        public string MinecraftDirectory { get; } = Path.Combine(rootDirectory, "minecraft");

        public string SettingsFilePath { get; } = Path.Combine(rootDirectory, "config", "settings.json");

        public string InstancesFilePath { get; } = Path.Combine(rootDirectory, "instances", "instances.json");

        public string AccountsFilePath { get; } = Path.Combine(rootDirectory, "config", "accounts.json");

        public string DownloadHistoryFilePath { get; } = Path.Combine(rootDirectory, "config", "download-history.json");

        public string PluginsDirectory { get; } = Path.Combine(rootDirectory, "plugins");

        public string IconsDirectory { get; } = Path.Combine(rootDirectory, "cache", "icons");
    }
}
