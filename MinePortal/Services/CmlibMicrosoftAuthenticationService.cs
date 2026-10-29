using CmlLib.Core.Auth;
using CmlLib.Core.Auth.Microsoft;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensibility;
using MinePortal.Helpers;
using MinePortal.Models;
using XboxAuthNet.Game;
using XboxAuthNet.Game.Msal;

namespace MinePortal.Services;

public sealed class CmlibMicrosoftAuthenticationService(
    IAppDataPaths appDataPaths,
    ISecureTokenStore secureTokenStore,
    ISettingsService settingsService) : IAuthenticationService
{
    private const string AccountsSecureKey = "je-accounts";
    private const string BundledMicrosoftClientId = "411e4d44-6db4-4184-a6d1-0df8f236cb3b";
    private const string DeveloperClientIdEnvironmentVariable = "MINEPORTAL_MICROSOFT_CLIENT_ID";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Account? _currentAccount;
    private List<Account> _accounts = [];

    public event EventHandler<Account?>? CurrentAccountChanged;

    public event EventHandler<string>? AuthenticationStatusChanged;

    public async Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_currentAccount is not null
                && _currentAccount.MinecraftAccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
            {
                return _currentAccount;
            }

            try
            {
                AuthenticationStatusChanged?.Invoke(this, "Restoring Microsoft account...");

                var loginHandler = await CreateLoginHandlerAsync(cancellationToken);
                var app = await CreateMsalApplicationAsync();
                var settings = await settingsService.LoadAsync(cancellationToken);
                var authenticator = loginHandler.CreateAuthenticatorWithDefaultAccount();

                authenticator.AddMsalOAuth(app, msal => msal.Silent());
                authenticator.AddXboxAuthForJE(xbox => xbox.Basic());
                authenticator.AddJEAuthenticator();

                var session = await authenticator.ExecuteForLauncherAsync();
                _currentAccount = MapSession(session, isActive: true);
                await UpsertAccountAsync(_currentAccount, settings, makeActive: true, cancellationToken);
                await PersistAccountsFileAsync(cancellationToken);
                return _currentAccount;
            }
            catch
            {
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureAccountRegistryLoadedAsync(cancellationToken);
            return _accounts
                .Select(account => account with { IsActive = account.Id == _currentAccount?.Id || ( _currentAccount is null && account.IsActive) })
                .OrderByDescending(account => account.IsActive)
                .ThenBy(account => account.Username)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            AuthenticationStatusChanged?.Invoke(this, "Opening Microsoft login...");

            var loginHandler = await CreateLoginHandlerAsync(cancellationToken);
            var app = await CreateMsalApplicationAsync();
            var settings = await settingsService.LoadAsync(cancellationToken);
            var authenticator = loginHandler.CreateAuthenticatorWithNewAccount();

            authenticator.AddMsalOAuth(
                app,
                msal => msal.Interactive(builder => builder.WithCustomWebUi(new MinePortalMsalWebUi())));
            authenticator.AddXboxAuthForJE(xbox => xbox.Basic());
            authenticator.AddForceJEAuthenticator();

            var session = await authenticator.ExecuteForLauncherAsync();

            _currentAccount = MapSession(session, isActive: true);
            await UpsertAccountAsync(_currentAccount, settings, makeActive: true, cancellationToken);
            await PersistAccountsFileAsync(cancellationToken);
            CurrentAccountChanged?.Invoke(this, _currentAccount);
            AuthenticationStatusChanged?.Invoke(this, $"Signed in as {_currentAccount.Username}.");

            return _currentAccount;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetActiveAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureAccountRegistryLoadedAsync(cancellationToken);
            var account = _accounts.FirstOrDefault(candidate => candidate.Id == accountId)
                          ?? throw new InvalidOperationException("The selected account was not found.");

            var settings = await settingsService.LoadAsync(cancellationToken);
            settings.ActiveAccountId = account.Id;
            await settingsService.SaveAsync(settings, cancellationToken);

            _accounts = _accounts
                .Select(candidate => candidate with { IsActive = candidate.Id == account.Id })
                .ToList();
            _currentAccount = account with { IsActive = true };
            CurrentAccountChanged?.Invoke(this, _currentAccount);
            AuthenticationStatusChanged?.Invoke(this, $"Active account set to {_currentAccount.Username}.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RemoveAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await EnsureAccountRegistryLoadedAsync(cancellationToken);
            var removingActive = string.Equals(_currentAccount?.Id, accountId, StringComparison.OrdinalIgnoreCase)
                                 || _accounts.Any(account => account.Id == accountId && account.IsActive);

            _accounts = _accounts.Where(account => account.Id != accountId).ToList();

            var settings = await settingsService.LoadAsync(cancellationToken);
            if (string.Equals(settings.ActiveAccountId, accountId, StringComparison.OrdinalIgnoreCase))
            {
                settings.ActiveAccountId = _accounts.FirstOrDefault()?.Id ?? string.Empty;
                await settingsService.SaveAsync(settings, cancellationToken);
            }

            if (removingActive)
            {
                await SignOutSessionAsync(cancellationToken);
                _currentAccount = _accounts.FirstOrDefault();
                if (_currentAccount is not null)
                {
                    _currentAccount = _currentAccount with { IsActive = true };
                    _accounts = _accounts
                        .Select(account => account with { IsActive = account.Id == _currentAccount.Id })
                        .ToList();
                }

                CurrentAccountChanged?.Invoke(this, _currentAccount);
            }

            await SaveAccountRegistryAsync(cancellationToken);
            AuthenticationStatusChanged?.Invoke(this, "Account removed.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            AuthenticationStatusChanged?.Invoke(this, "Signing out...");
            await SignOutSessionAsync(cancellationToken);

            if (_currentAccount is not null)
            {
                _accounts = _accounts.Where(account => account.Id != _currentAccount.Id).ToList();
            }

            _currentAccount = null;
            var settings = await settingsService.LoadAsync(cancellationToken);
            settings.ActiveAccountId = _accounts.FirstOrDefault()?.Id ?? string.Empty;
            await settingsService.SaveAsync(settings, cancellationToken);
            await SaveAccountRegistryAsync(cancellationToken);
            await PersistAccountsFileAsync(cancellationToken);

            CurrentAccountChanged?.Invoke(this, null);
            AuthenticationStatusChanged?.Invoke(this, "Signed out.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SignOutSessionAsync(CancellationToken cancellationToken)
    {
        var loginHandler = await CreateLoginHandlerAsync(cancellationToken);
        var app = await CreateMsalApplicationAsync();
        var authenticator = loginHandler.CreateAuthenticatorWithDefaultAccount();

        authenticator.AddMsalOAuth(app, msal => msal.ClearSession());
        authenticator.AddXboxAuthSignout();
        authenticator.AddJESignout();

        await authenticator.ExecuteForLauncherAsync();
        await PersistAccountsFileAsync(cancellationToken);
    }

    private async Task<JELoginHandler> CreateLoginHandlerAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(appDataPaths.AccountsFilePath)!);
        await RestoreAccountsFileAsync(cancellationToken);

        return new JELoginHandlerBuilder()
            .WithAccountManager(appDataPaths.AccountsFilePath)
            .Build();
    }

    private async Task RestoreAccountsFileAsync(CancellationToken cancellationToken)
    {
        var secureBytes = await secureTokenStore.ReadAsync(AccountsSecureKey, cancellationToken);
        if (secureBytes is not null)
        {
            await File.WriteAllBytesAsync(appDataPaths.AccountsFilePath, secureBytes, cancellationToken);
            return;
        }

        if (File.Exists(appDataPaths.AccountsFilePath))
        {
            var plainBytes = await File.ReadAllBytesAsync(appDataPaths.AccountsFilePath, cancellationToken);
            await secureTokenStore.WriteAsync(AccountsSecureKey, plainBytes, cancellationToken);
            var migratedPath = $"{appDataPaths.AccountsFilePath}.migrated";
            if (!File.Exists(migratedPath))
            {
                File.Copy(appDataPaths.AccountsFilePath, migratedPath, overwrite: false);
            }
        }
    }

    private async Task PersistAccountsFileAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(appDataPaths.AccountsFilePath))
        {
            await secureTokenStore.DeleteAsync(AccountsSecureKey, cancellationToken);
            return;
        }

        var plainBytes = await File.ReadAllBytesAsync(appDataPaths.AccountsFilePath, cancellationToken);
        await secureTokenStore.WriteAsync(AccountsSecureKey, plainBytes, cancellationToken);
    }

    private async Task EnsureAccountRegistryLoadedAsync(CancellationToken cancellationToken)
    {
        if (_accounts.Count > 0 || _currentAccount is not null)
        {
            return;
        }

        var registryBytes = await secureTokenStore.ReadAsync("account-registry", cancellationToken);
        if (registryBytes is null)
        {
            return;
        }

        var json = System.Text.Encoding.UTF8.GetString(registryBytes);
        var registry = System.Text.Json.JsonSerializer.Deserialize<AccountRegistry>(json);
        _accounts = registry?.Accounts ?? [];
        if (!string.IsNullOrWhiteSpace(registry?.ActiveAccountId))
        {
            _currentAccount = _accounts.FirstOrDefault(account => account.Id == registry.ActiveAccountId);
        }
    }

    private async Task UpsertAccountAsync(
        Account account,
        LauncherSettings settings,
        bool makeActive,
        CancellationToken cancellationToken)
    {
        await EnsureAccountRegistryLoadedAsync(cancellationToken);
        _accounts = _accounts
            .Where(candidate => candidate.Id != account.Id)
            .Select(candidate => candidate with { IsActive = false })
            .ToList();
        _accounts.Insert(0, account with { IsActive = makeActive });

        if (makeActive)
        {
            settings.ActiveAccountId = account.Id;
            await settingsService.SaveAsync(settings, cancellationToken);
        }

        await SaveAccountRegistryAsync(cancellationToken);
    }

    private async Task SaveAccountRegistryAsync(CancellationToken cancellationToken)
    {
        var registry = new AccountRegistry
        {
            ActiveAccountId = _currentAccount?.Id ?? _accounts.FirstOrDefault(account => account.IsActive)?.Id,
            Accounts = _accounts
                .Select(account => account with
                {
                    MinecraftAccessToken = string.Empty
                })
                .ToList()
        };

        var json = System.Text.Json.JsonSerializer.Serialize(registry);
        await secureTokenStore.WriteAsync(
            "account-registry",
            System.Text.Encoding.UTF8.GetBytes(json),
            cancellationToken);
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

    private static Account MapSession(MSession session, bool isActive)
    {
        var username = string.IsNullOrWhiteSpace(session.Username) ? "Microsoft account" : session.Username;
        var uuid = string.IsNullOrWhiteSpace(session.UUID) ? username : session.UUID;

        return new Account(
            uuid,
            username,
            username,
            null,
            isActive)
        {
            MinecraftAccessToken = session.AccessToken ?? string.Empty,
            Xuid = session.Xuid ?? string.Empty,
            MinecraftAccessTokenExpiresAt = DateTimeOffset.UtcNow.AddHours(1)
        };
    }

    private sealed class AccountRegistry
    {
        public string? ActiveAccountId { get; set; }

        public List<Account> Accounts { get; set; } = [];
    }
}
