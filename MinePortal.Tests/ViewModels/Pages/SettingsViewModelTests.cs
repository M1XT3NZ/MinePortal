using System.Reflection;
using MinePortal.Helpers;

namespace MinePortal.Tests.ViewModels.Pages;

public sealed class SettingsViewModelTests
{
    [Fact]
    public async Task Initialize_ForcesEnglishWhenLanguageIsMissing()
    {
        var settings = new LauncherSettings
        {
            Language = " ",
            EnableAutomaticUpdates = false
        };
        var viewModel = CreateViewModel(settings);

        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("English", viewModel.Settings.Language);
        Assert.Equal("English", viewModel.SelectedLanguage);
        Assert.Contains("English", viewModel.Languages);
        Assert.Contains("Deutsch", viewModel.Languages);
        Assert.Contains("Español", viewModel.Languages);
        Assert.Contains("Français", viewModel.Languages);
    }

    [Fact]
    public async Task CheckForUpdates_UsesLauncherUpdateService()
    {
        var settings = new LauncherSettings { EnableAutomaticUpdates = false };
        var expected = new LauncherUpdateCheckResult(
            true,
            Constants.ApplicationVersion,
            "9.9.9",
            "https://example.com/MinePortal.zip",
            "Release notes",
            "MinePortal 9.9.9 is available.");
        var viewModel = CreateViewModel(settings, expected);

        await viewModel.InitializeCommand.ExecuteAsync(null);
        await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

        Assert.Same(expected, viewModel.UpdateCheckResult);
        Assert.Equal(expected.Message, viewModel.UpdateStatusMessage);
        Assert.Equal(expected.Message, viewModel.StatusMessage);
        Assert.True(viewModel.HasUpdateReleaseNotes);
    }

    private static SettingsViewModel CreateViewModel(
        LauncherSettings settings,
        LauncherUpdateCheckResult? updateResult = null)
    {
        var settingsService = CreateProxy<ISettingsService>((method, args) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(settings),
            nameof(ISettingsService.SaveAsync) => Task.CompletedTask,
            _ => throw new NotSupportedException(method.Name)
        });

        var javaService = CreateProxy<IJavaService>((method, _) => method.Name switch
        {
            nameof(IJavaService.FindInstallationsAsync) =>
                Task.FromResult<IReadOnlyList<JavaInstallation>>([]),
            nameof(IJavaService.InvalidateDiscoveryCache) => null,
            _ => throw new NotSupportedException(method.Name)
        });

        var updateService = CreateProxy<ILauncherUpdateService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(ILauncherUpdateService.ShutdownRequested)}"
                or $"remove_{nameof(ILauncherUpdateService.ShutdownRequested)}")
            {
                return null;
            }

            return method.Name switch
            {
                nameof(ILauncherUpdateService.CheckForUpdatesAsync) =>
                    Task.FromResult(updateResult ?? new LauncherUpdateCheckResult(
                        false,
                        Constants.ApplicationVersion,
                        null,
                        null,
                        null,
                        "Up to date.")),
                _ => throw new NotSupportedException(method.Name)
            };
        });

        var pluginService = CreateProxy<IPluginService>((method, _) => method.Name switch
        {
            nameof(IPluginService.LoadPluginsAsync) => Task.CompletedTask,
            nameof(IPluginService.SetSandboxModeAsync) => Task.CompletedTask,
            $"get_{nameof(IPluginService.LoadedPlugins)}" => Array.Empty<LoadedPluginInfo>(),
            $"get_{nameof(IPluginService.Logs)}" => Array.Empty<string>(),
            $"get_{nameof(IPluginService.PluginsDirectory)}" => Path.Combine(Path.GetTempPath(), "plugins"),
            $"get_{nameof(IPluginService.SandboxMode)}" => PluginSandboxMode.InProcess,
            $"get_{nameof(IPluginService.SandboxStatusMessage)}" => "in-process",
            _ => throw new NotSupportedException(method.Name)
        });

        return new SettingsViewModel(
            settingsService,
            javaService,
            Unused<IJavaRuntimeInstaller>(),
            Unused<IFilePickerService>(),
            updateService,
            pluginService,
            Unused<IConfirmationDialogService>());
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
