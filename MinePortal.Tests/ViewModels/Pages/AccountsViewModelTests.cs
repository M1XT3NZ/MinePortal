using System.Reflection;
using Avalonia.Media;

namespace MinePortal.Tests.ViewModels.Pages;

public sealed class AccountsViewModelTests
{
    [Fact]
    public async Task Initialize_LoadsSavedAccount()
    {
        var account = new Account("id", "Alex", "alex@example.com", null, true)
        {
            MinecraftAccessToken = "token"
        };
        var viewModel = CreateViewModel(account);

        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Equal(account, viewModel.CurrentAccount);
        Assert.Equal("Alex", viewModel.Username);
        Assert.Contains("Signed in as Alex", viewModel.StatusMessage, StringComparison.Ordinal);
        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Initialize_WhenSignedOut_ShowsNotSignedInLabels()
    {
        var viewModel = CreateViewModel(null);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Null(viewModel.CurrentAccount);
        Assert.Equal("Not signed in", viewModel.Username);
        Assert.Contains("No Microsoft account", viewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(viewModel.HasAccount);
    }

    [Fact]
    public async Task LoginCommand_CanExecuteWhenNotBusy()
    {
        var viewModel = CreateViewModel(null);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsBusy);
        Assert.True(viewModel.LoginCommand.CanExecute(null));
    }

    private static AccountsViewModel CreateViewModel(Account? account)
    {
        var authentication = CreateProxy<IAuthenticationService>((method, _) =>
        {
            if (method.Name is $"add_{nameof(IAuthenticationService.AuthenticationStatusChanged)}"
                or $"remove_{nameof(IAuthenticationService.AuthenticationStatusChanged)}"
                or $"add_{nameof(IAuthenticationService.CurrentAccountChanged)}"
                or $"remove_{nameof(IAuthenticationService.CurrentAccountChanged)}")
            {
                return null;
            }

            return method.Name switch
            {
                nameof(IAuthenticationService.GetCurrentAccountAsync) => Task.FromResult<Account?>(account),
                nameof(IAuthenticationService.GetAccountsAsync) =>
                    Task.FromResult<IReadOnlyList<Account>>(account is null ? [] : [account]),
                $"get_{nameof(IAuthenticationService.CurrentAccount)}" => account,
                _ => throw new NotSupportedException(method.Name)
            };
        });

        var remoteImage = CreateProxy<IRemoteImageService>((method, _) => method.Name switch
        {
            nameof(IRemoteImageService.LoadAsync) => Task.FromResult<IImage?>(null),
            _ => throw new NotSupportedException(method.Name)
        });

        return new AccountsViewModel(authentication, remoteImage);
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
