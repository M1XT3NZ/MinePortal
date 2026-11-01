using System.Reflection;
using Avalonia.Media;
using MinePortal.Helpers;

namespace MinePortal.Tests.ViewModels.Shell;

public sealed class MainWindowViewModelTests
{
    [Fact]
    public async Task Initialize_LoadsThemeAndSkipsUpdateBannerWhenCurrent()
    {
        var viewModel = CreateViewModel();

        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Equal("Dark", viewModel.ThemeLabel);
        Assert.False(viewModel.HasLauncherUpdateBanner);
        Assert.Contains(viewModel.NavigationItems, item => item.Title == "Home");
    }

    private static MainWindowViewModel CreateViewModel()
    {
        var navigation = CreateProxy<INavigationService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(INavigationService.CurrentViewModelChanged)}"
                or $"remove_{nameof(INavigationService.CurrentViewModelChanged)}")
            {
                return null;
            }

            return method.Name switch
            {
                nameof(INavigationService.NavigateTo) => null,
                $"get_{nameof(INavigationService.CurrentViewModel)}" => null!,
                _ => throw new NotSupportedException(method.Name)
            };
        });

        var authentication = CreateProxy<IAuthenticationService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(IAuthenticationService.CurrentAccountChanged)}"
                or $"remove_{nameof(IAuthenticationService.CurrentAccountChanged)}"
                or $"add_{nameof(IAuthenticationService.AuthenticationStatusChanged)}"
                or $"remove_{nameof(IAuthenticationService.AuthenticationStatusChanged)}")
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

        var settingsService = CreateProxy<ISettingsService>((method, _) => method.Name switch
        {
            nameof(ISettingsService.LoadAsync) => Task.FromResult(new LauncherSettings
            {
                Theme = "Dark",
                EnableAutomaticUpdates = true
            }),
            nameof(ISettingsService.SaveAsync) => Task.CompletedTask,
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
                    Task.FromResult(new LauncherUpdateCheckResult(
                        false,
                        Constants.ApplicationVersion,
                        null,
                        null,
                        null,
                        "Up to date.")),
                _ => throw new NotSupportedException(method.Name)
            };
        });

        var remoteImage = CreateProxy<IRemoteImageService>((method, _) => method.Name switch
        {
            nameof(IRemoteImageService.LoadAsync) => Task.FromResult<IImage?>(null),
            _ => throw new NotSupportedException(method.Name)
        });

        return new MainWindowViewModel(
            navigation,
            authentication,
            settingsService,
            updateService,
            remoteImage);
    }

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
