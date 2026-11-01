using System.Reflection;
using MinePortal.Models;
using MinePortal.Services;
using MinePortal.ViewModels;

namespace MinePortal.Tests;

public sealed class ModpackInstallTests
{
    [Fact]
    public async Task InstallAsync_WhenDialogIsCancelled_DoesNotStartDownload()
    {
        var installCalls = 0;
        var viewModel = CreateViewModel(null, _ => installCalls++);

        await viewModel.InstallCommand.ExecuteAsync(null);

        Assert.Equal(0, installCalls);
        Assert.Equal("Modpack installation cancelled.", viewModel.StatusMessage);
    }

    [Fact]
    public async Task InstallAsync_WhenDialogIsAccepted_StartsDownloadWithOptions()
    {
        ModpackInstallOptions? receivedOptions = null;
        var options = CreateOptions("My custom pack");
        var viewModel = CreateViewModel(options, value => receivedOptions = value);

        await viewModel.InstallCommand.ExecuteAsync(null);

        Assert.Same(options, receivedOptions);
        Assert.Equal("My custom pack installed.", viewModel.StatusMessage);
    }

    [Fact]
    public void DialogOptions_UseEditedLaunchConfiguration()
    {
        var version = CreateVersion();
        var viewModel = new ModpackInstallDialogViewModel(
            CreateModpack(),
            [version],
            new LauncherSettings
            {
                MinimumRamMb = 3072,
                MaximumRamMb = 7168,
                JavaExecutablePath = "java-default"
            },
            Unused<IFilePickerService>())
        {
            InstanceName = "Edited name",
            JvmArguments = "-XX:+UseG1GC",
            ScreenWidth = 1600,
            ScreenHeight = 900
        };

        var options = viewModel.CreateOptions();

        Assert.Equal(version.FileId, options.CurseForgeFileId);
        Assert.Equal("Edited name", options.Configuration.Name);
        Assert.Equal(3072, options.Configuration.MinimumRamMb);
        Assert.Equal(7168, options.Configuration.MaximumRamMb);
        Assert.Equal("java-default", options.Configuration.JavaExecutablePath);
        Assert.Equal("-XX:+UseG1GC", options.Configuration.JvmArguments);
        Assert.Equal(1600, options.Configuration.ScreenWidth);
        Assert.Equal(900, options.Configuration.ScreenHeight);
    }

    [Fact]
    public void Dialog_DefaultsToModrinthVersionIdNotCurseForgeFileId()
    {
        var older = new ModpackFileVersion(
            1,
            "Older",
            "older.mrpack",
            DateTimeOffset.UtcNow.AddDays(-10),
            "Minecraft 1.21.1",
            ["1.21.1"])
        {
            ModrinthVersionId = "mr-old"
        };
        var newer = new ModpackFileVersion(
            2,
            "Newer",
            "newer.mrpack",
            DateTimeOffset.UtcNow,
            "Minecraft 1.21.1",
            ["1.21.1"])
        {
            ModrinthVersionId = "mr-new"
        };
        var modpack = CreateModpack() with
        {
            Provider = "Modrinth",
            ModrinthProjectId = "proj",
            ModrinthVersionId = "mr-old",
            CurseForgeFileId = 2
        };

        var viewModel = new ModpackInstallDialogViewModel(
            modpack,
            [newer, older],
            new LauncherSettings(),
            Unused<IFilePickerService>());

        Assert.Equal("mr-old", viewModel.SelectedVersion?.ModrinthVersionId);
    }

    private static ModpacksViewModel CreateViewModel(
        ModpackInstallOptions? dialogResult,
        Action<ModpackInstallOptions> onInstall)
    {
        var modpack = CreateModpack();
        var curseForgeService = CreateProxy<ICurseForgeService>((method, args) => method.Name switch
        {
            nameof(ICurseForgeService.GetModpackFilesAsync) =>
                Task.FromResult<IReadOnlyList<ModpackFileVersion>>([CreateVersion()]),
            nameof(ICurseForgeService.InstallModpackAsync) =>
                Install((ModpackInstallOptions)args![1]!),
            _ => throw new NotSupportedException(method.Name)
        });
        var dialogService = CreateProxy<IModpackInstallDialogService>((method, _) => method.Name switch
        {
            nameof(IModpackInstallDialogService.ShowAsync) =>
                Task.FromResult(dialogResult),
            _ => throw new NotSupportedException(method.Name)
        });
        var settingsService = CreateProxy<ISettingsService>((method, _) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(new LauncherSettings()),
            _ => throw new NotSupportedException(method.Name)
        });
        var remoteImageService = Unused<IRemoteImageService>();
        var navigationService = CreateProxy<INavigationService>((method, _) => method.Name switch
        {
            nameof(INavigationService.NavigateTo) => null!,
            _ => throw new NotSupportedException(method.Name)
        });
        var minecraftService = CreateProxy<IMinecraftService>((method, _) => method.Name switch
        {
            nameof(IMinecraftService.GetAvailableVersionsAsync) =>
                Task.FromResult<IReadOnlyList<MinecraftVersion>>([]),
            _ => throw new NotSupportedException(method.Name)
        });
        var viewModel = new ModpacksViewModel(
            curseForgeService,
            Unused<IModrinthService>(),
            remoteImageService,
            settingsService,
            dialogService,
            navigationService,
            minecraftService)
        {
            SelectedModpack = new ModpackCardViewModel(modpack, remoteImageService)
        };
        return viewModel;

        Task<MinecraftInstance> Install(ModpackInstallOptions options)
        {
            onInstall(options);
            return Task.FromResult(new MinecraftInstance(
                "installed",
                options.Configuration.Name,
                InstanceType.CurseForge,
                "1.21.1",
                "neoforge",
                null,
                null,
                0,
                true,
                false));
        }
    }

    private static ModpackInstallOptions CreateOptions(string name) => new(
        123,
        new MinecraftInstanceConfiguration
        {
            Name = name,
            MinimumRamMb = 2048,
            MaximumRamMb = 6144,
            ScreenWidth = 1280,
            ScreenHeight = 720
        });

    private static Modpack CreateModpack() => new(
        "pack",
        "Test pack",
        "Author",
        "Summary",
        "1.21.1",

        "Tech",
        "https://example.com/modpack",
        1,
        false,
        false)
    {
        CurseForgeProjectId = 456,
        CurseForgeFileId = 123,
        Slug = "test-pack"
    };

    private static ModpackFileVersion CreateVersion() => new(
        123,
        "Release",
        "pack.zip",
        DateTimeOffset.UtcNow,
        "Minecraft 1.21.1",
        ["1.21.1"]);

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
            Handler(targetMethod ?? throw new InvalidOperationException(), args);
    }
}
