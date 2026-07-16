using System.Runtime.InteropServices;
using CmlLib.Core.Auth;
using CmlLib.Core.Auth.Microsoft;
using Microsoft.Identity.Client;
using MinePortal.Helpers;
using MinePortal.Models;
using XboxAuthNet.Game;
using XboxAuthNet.Game.Msal;

namespace MinePortal.Services;

public sealed class CmlibMicrosoftAuthenticationService(IAppDataPaths appDataPaths) : IAuthenticationService
{
    // App/developer configuration. A public client id is not a secret, but users
    // should not have to see or edit it.
    //f10bc9ea-100b-49ae-8a4a-dc6fd9bafbe3
    //private const string BundledMicrosoftClientId = "411e4d44-6db4-4184-a6d1-0df8f236cb3b";
    private const string BundledMicrosoftClientId = "f10bc9ea-100b-49ae-8a4a-dc6fd9bafbe3";
    private const string DeveloperClientIdEnvironmentVariable = "MINEPORTAL_MICROSOFT_CLIENT_ID";

    private Account? _currentAccount;

    public event EventHandler<Account?>? CurrentAccountChanged;

    public event EventHandler<string>? AuthenticationStatusChanged;

    public async Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default)
    {
        if (_currentAccount is not null
            && _currentAccount.MinecraftAccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            return _currentAccount;
        }

        try
        {
            AuthenticationStatusChanged?.Invoke(this, "Restoring Microsoft account...");

            var loginHandler = CreateLoginHandler();
            var app = await CreateMsalApplicationAsync();
            var authenticator = loginHandler.CreateAuthenticatorWithDefaultAccount();

            authenticator.AddMsalOAuth(app, msal => msal.Silent());
            authenticator.AddXboxAuthForJE(xbox => xbox.Basic());
            authenticator.AddJEAuthenticator();

            var session = await authenticator.ExecuteForLauncherAsync();
            _currentAccount = MapSession(session);
            return _currentAccount;
        }
        catch
        {
            return null;
        }
    }

    public async Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default)
    {
        AuthenticationStatusChanged?.Invoke(this, "Opening Microsoft login...");

        var loginHandler = CreateLoginHandler();
        var app = await CreateMsalApplicationAsync();
        var authenticator = loginHandler.CreateAuthenticatorWithNewAccount();

        authenticator.AddMsalOAuth(app, msal =>
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? msal.EmbeddedWebView()
                : msal.SystemBrowser());
        authenticator.AddXboxAuthForJE(xbox => xbox.Basic());
        authenticator.AddForceJEAuthenticator();

        var session = await authenticator.ExecuteForLauncherAsync();

        _currentAccount = MapSession(session);
        CurrentAccountChanged?.Invoke(this, _currentAccount);
        AuthenticationStatusChanged?.Invoke(this, $"Signed in as {_currentAccount.Username}.");

        return _currentAccount;
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        AuthenticationStatusChanged?.Invoke(this, "Signing out...");

        var loginHandler = CreateLoginHandler();
        var app = await CreateMsalApplicationAsync();
        var authenticator = loginHandler.CreateAuthenticatorWithDefaultAccount();

        authenticator.AddMsalOAuth(app, msal => msal.ClearSession());
        authenticator.AddXboxAuthSignout();
        authenticator.AddJESignout();

        await authenticator.ExecuteForLauncherAsync();

        _currentAccount = null;
        CurrentAccountChanged?.Invoke(this, null);
        AuthenticationStatusChanged?.Invoke(this, "Signed out.");
    }

    private JELoginHandler CreateLoginHandler()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(appDataPaths.AccountsFilePath)!);

        return new JELoginHandlerBuilder()
            .WithAccountManager(appDataPaths.AccountsFilePath)
            .Build();
    }

    private static Task<IPublicClientApplication> CreateMsalApplicationAsync()
    {
        var clientId = BundledMicrosoftClientId.Trim();

        if (string.IsNullOrWhiteSpace(clientId))
        {
            clientId = Environment.GetEnvironmentVariable(DeveloperClientIdEnvironmentVariable)?.Trim() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException(
                "MinePortal is missing its Microsoft authentication client id. This is an application configuration issue, not a user setting.");
        }

        return MsalClientHelper.BuildApplicationWithCache(clientId);
    }

    private static Account MapSession(MSession session)
    {
        var username = string.IsNullOrWhiteSpace(session.Username) ? "Microsoft account" : session.Username;
        var uuid = string.IsNullOrWhiteSpace(session.UUID) ? username : session.UUID;

        return new Account(
            uuid,
            username,
            username,
            null,
            true)
        {
            MinecraftAccessToken = session.AccessToken ?? string.Empty,
            Xuid = session.Xuid ?? string.Empty,
            MinecraftAccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        };
    }
}
