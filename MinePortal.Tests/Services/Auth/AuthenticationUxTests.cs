using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class AuthenticationUxTests
{
    [Fact]
    public void MockAuthenticationService_ProvidesPreviewAccount()
    {
        var service = new AuthenticationService();
        Assert.NotNull(service.CurrentAccount);
        Assert.Equal("StevePreview", service.CurrentAccount!.Username);
        Assert.False(service.CurrentAccount.NeedsReauthentication);
    }

    [Fact]
    public void Account_NeedsReauthentication_PreservesPreviewUsername()
    {
        var preview = new Account("id", "Alex", "alex@example.com", null, true)
        {
            NeedsReauthentication = true,
            MinecraftAccessToken = string.Empty
        };

        Assert.True(preview.NeedsReauthentication);
        Assert.Equal("Alex", preview.Username);
        Assert.True(string.IsNullOrWhiteSpace(preview.MinecraftAccessToken));
    }

    [Fact]
    public async Task MockAuthenticationService_LoginReplacesPreview()
    {
        var service = new AuthenticationService();
        var account = await service.LoginWithMicrosoftAsync();
        Assert.Equal("AlexPortal", account.Username);
        Assert.Same(account, service.CurrentAccount);
    }
}
