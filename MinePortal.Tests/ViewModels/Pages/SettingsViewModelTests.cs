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
        Assert.True(viewModel.IsGeneralTab);
        Assert.Equal("Changes save automatically.", viewModel.StatusMessage);
    }

    [Fact]
    public async Task SelectJavaTab_SwitchesVisibleSection()
    {
        var settings = new LauncherSettings { EnableAutomaticUpdates = false };
        var viewModel = CreateViewModel(settings);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.True(viewModel.SelectJavaTabCommand.CanExecute(null));
        viewModel.SelectJavaTabCommand.Execute(null);

        Assert.True(viewModel.IsJavaTab);
        Assert.False(viewModel.IsGeneralTab);
    }

    [Fact]
    public async Task SelectAdvancedTab_SwitchesVisibleSection()
    {
        var settings = new LauncherSettings { EnableAutomaticUpdates = false };
        var viewModel = CreateViewModel(settings);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        viewModel.SelectAdvancedTabCommand.Execute(null);

        Assert.True(viewModel.IsAdvancedTab);
        Assert.False(viewModel.IsGeneralTab);
    }

    [Fact]
    public async Task Initialize_NormalizesUnsupportedLanguageToEnglish()
    {
        var settings = new LauncherSettings
        {
            Language = "Nederlands",
            EnableAutomaticUpdates = false
        };
        var viewModel = CreateViewModel(settings);

        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("English", viewModel.SelectedLanguage);
        Assert.Equal("English", viewModel.Settings.Language);
    }

    [Fact]
    public async Task ChangingMinimizeWhilePlaying_AutosavesSettings()
    {
        var settings = new LauncherSettings { EnableAutomaticUpdates = false };
        var saveCount = 0;
        var viewModel = CreateViewModel(settings, saveCallback: () => saveCount++);
        await viewModel.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(0, saveCount);

        viewModel.Settings.MinimizeLauncherWhilePlaying = true;
        await Task.Delay(700);

        Assert.True(saveCount >= 1);
        Assert.True(settings.MinimizeLauncherWhilePlaying);
    }

    [Fact]
    public async Task ChangingTheme_AutosavesSettings()
    {
        var settings = new LauncherSettings
        {
            Theme = "Dark",
            EnableAutomaticUpdates = false
        };
        var saveCount = 0;
        var viewModel = CreateViewModel(settings, saveCallback: () => saveCount++);
        await viewModel.InitializeCommand.ExecuteAsync(null);
        Assert.Equal(0, saveCount);

        viewModel.Settings.Theme = "Light";
        await Task.Delay(700);

        Assert.True(saveCount >= 1);
        Assert.Equal("Light", settings.Theme);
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
        LauncherUpdateCheckResult? updateResult = null,
        Action? saveCallback = null)
    {
        var settingsService = CreateProxy<ISettingsService>((method, args) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(settings),
            nameof(ISettingsService.SaveAsync) => Save(),
            _ => throw new NotSupportedException(method.Name)
        });

        Task Save()
        {
            saveCallback?.Invoke();
            return Task.CompletedTask;
        }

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

        return new SettingsViewModel(
            settingsService,
            javaService,
            Unused<IJavaRuntimeInstaller>(),
            Unused<IFilePickerService>(),
            updateService,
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
