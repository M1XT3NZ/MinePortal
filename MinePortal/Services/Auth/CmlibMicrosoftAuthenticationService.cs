using CmlLib.Core.Auth;
using CmlLib.Core.Auth.Microsoft;
using CmlLib.Core.Auth.Microsoft.Sessions;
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
    private const string AccountRegistrySecureKey = "account-registry";
    private const string BundledMicrosoftClientId = "411e4d44-6db4-4184-a6d1-0df8f236cb3b";
    private const string DeveloperClientIdEnvironmentVariable = "MINEPORTAL_MICROSOFT_CLIENT_ID";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Account? _currentAccount;
    private List<Account> _accounts = [];
    private JELoginHandler? _loginHandler;
    private IPublicClientApplication? _msalApplication;
    private Task<IPublicClientApplication>? _msalApplicationTask;

    public event EventHandler<Account?>? CurrentAccountChanged;

    public event EventHandler<string>? AuthenticationStatusChanged;

    public Account? CurrentAccount => _currentAccount;

    public async Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_currentAccount is not null
                && !string.IsNullOrWhiteSpace(_currentAccount.MinecraftAccessToken)
                && _currentAccount.MinecraftAccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(5))
            {
                return _currentAccount;
            }

            try
            {
                AuthenticationStatusChanged?.Invoke(this, "Restoring Microsoft account...");
                var settings = await settingsService.LoadAsync(cancellationToken);
                await EnsureAccountRegistryLoadedAsync(settings, cancellationToken);
                var accountId = ResolvePreferredAccountId(settings);

                // Show the known username immediately while silent MSAL restore runs.
                PublishRegistryPreview(accountId);
                var preview = _currentAccount;

                var restored = await AuthenticateSilentlyCoreAsync(accountId, settings, cancellationToken);
                if (restored is not null)
                {
                    _currentAccount = restored;
                    CurrentAccountChanged?.Invoke(this, _currentAccount);
                    AuthenticationStatusChanged?.Invoke(this, $"Signed in as {restored.Username}.");
                    return _currentAccount;
                }

                // Silent restore failed — keep registry identity with a re-auth flag for UI.
                if (preview is not null)
                {
                    _currentAccount = preview with
                    {
                        NeedsReauthentication = true,
                        MinecraftAccessToken = string.Empty
                    };
                    CurrentAccountChanged?.Invoke(this, _currentAccount);
                    AuthenticationStatusChanged?.Invoke(
                        this,
                        $"Could not restore {preview.Username}. Sign in again to play online.");
                    return _currentAccount;
                }

                return null;
            }
            catch
            {
                return _currentAccount;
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
            var settings = await settingsService.LoadAsync(cancellationToken);
            await EnsureAccountRegistryLoadedAsync(settings, cancellationToken);
            var activeId = _currentAccount?.Id ?? settings.ActiveAccountId;
            return _accounts
                .Select(account => account with
                {
                    IsActive = !string.IsNullOrWhiteSpace(activeId)
                               && string.Equals(account.Id, activeId, StringComparison.OrdinalIgnoreCase)
                })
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
            var settings = await settingsService.LoadAsync(cancellationToken);
            await EnsureAccountRegistryLoadedAsync(settings, cancellationToken);
            var account = _accounts.FirstOrDefault(candidate =>
                              string.Equals(candidate.Id, accountId, StringComparison.OrdinalIgnoreCase))
                          ?? throw new InvalidOperationException("The selected account was not found.");

            settings.ActiveAccountId = account.Id;
            await settingsService.SaveAsync(settings, cancellationToken);

            AuthenticationStatusChanged?.Invoke(this, $"Restoring {account.Username}...");
            try
            {
                _currentAccount = await AuthenticateSilentlyCoreAsync(account.Id, settings, cancellationToken);
                if (_currentAccount is null)
                {
                    _accounts = _accounts
                        .Select(candidate => candidate with
                        {
                            IsActive = string.Equals(candidate.Id, account.Id, StringComparison.OrdinalIgnoreCase),
                            MinecraftAccessToken = string.Equals(candidate.Id, account.Id, StringComparison.OrdinalIgnoreCase)
                                ? string.Empty
                                : candidate.MinecraftAccessToken
                        })
                        .ToList();
                    _currentAccount = account with { IsActive = true, MinecraftAccessToken = string.Empty };
                    await SaveAccountRegistryAsync(cancellationToken);
                    CurrentAccountChanged?.Invoke(this, null);
                    AuthenticationStatusChanged?.Invoke(
                        this,
                        $"{account.Username} is selected, but silent restore failed. Use Refresh login.");
                    return;
                }

                CurrentAccountChanged?.Invoke(this, _currentAccount);
                AuthenticationStatusChanged?.Invoke(this, $"Active account set to {_currentAccount.Username}.");
            }
            catch (Exception exception)
            {
                _currentAccount = account with { IsActive = true, MinecraftAccessToken = string.Empty };
                await SaveAccountRegistryAsync(cancellationToken);
                CurrentAccountChanged?.Invoke(this, null);
                AuthenticationStatusChanged?.Invoke(
                    this,
                    $"Could not restore {account.Username}: {exception.Message}");
            }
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
            var settings = await settingsService.LoadAsync(cancellationToken);
            await EnsureAccountRegistryLoadedAsync(settings, cancellationToken);
            var removingActive = string.Equals(_currentAccount?.Id, accountId, StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(settings.ActiveAccountId, accountId, StringComparison.OrdinalIgnoreCase)
                                 || _accounts.Any(account =>
                                     account.Id == accountId && account.IsActive);

            await SignOutSessionAsync(accountId, cancellationToken);

            _accounts = _accounts
                .Where(account => !string.Equals(account.Id, accountId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (string.Equals(settings.ActiveAccountId, accountId, StringComparison.OrdinalIgnoreCase))
            {
                settings.ActiveAccountId = _accounts.FirstOrDefault()?.Id ?? string.Empty;
                await settingsService.SaveAsync(settings, cancellationToken);
            }

            if (removingActive)
            {
                _currentAccount = null;
                if (!string.IsNullOrWhiteSpace(settings.ActiveAccountId))
                {
                    _currentAccount = await AuthenticateSilentlyCoreAsync(
                        settings.ActiveAccountId,
                        settings,
                        cancellationToken);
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
            var settings = await settingsService.LoadAsync(cancellationToken);
            var activeId = _currentAccount?.Id ?? settings.ActiveAccountId;
            if (!string.IsNullOrWhiteSpace(activeId))
            {
                await SignOutSessionAsync(activeId, cancellationToken);
                _accounts = _accounts
                    .Where(account => !string.Equals(account.Id, activeId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            _currentAccount = null;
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

    private async Task<Account?> AuthenticateSilentlyCoreAsync(
        string? preferredAccountId,
        LauncherSettings settings,
        CancellationToken cancellationToken)
    {
        var loginHandler = await CreateLoginHandlerAsync(cancellationToken);
        var app = await CreateMsalApplicationAsync();
        var jeAccount = FindJeAccount(loginHandler, preferredAccountId);

        var authenticator = jeAccount is not null
            ? loginHandler.CreateAuthenticator(jeAccount, cancellationToken)
            : loginHandler.CreateAuthenticatorWithDefaultAccount(cancellationToken);

        authenticator.AddMsalOAuth(app, msal => msal.Silent());
        authenticator.AddXboxAuthForJE(xbox => xbox.Basic());
        authenticator.AddJEAuthenticator();

        var session = await authenticator.ExecuteForLauncherAsync();
        var mapped = MapSession(session, isActive: true);

        // Prefer keeping the requested id when UUID mapping differs slightly.
        if (!string.IsNullOrWhiteSpace(preferredAccountId)
            && !string.Equals(mapped.Id, preferredAccountId, StringComparison.OrdinalIgnoreCase)
            && _accounts.Any(account =>
                string.Equals(account.Id, preferredAccountId, StringComparison.OrdinalIgnoreCase)))
        {
            mapped = mapped with { Id = preferredAccountId };
        }

        await UpsertAccountAsync(mapped, settings, makeActive: true, cancellationToken);
        await PersistAccountsFileAsync(cancellationToken);
        return mapped;
    }

    private async Task SignOutSessionAsync(string? accountId, CancellationToken cancellationToken)
    {
        try
        {
            var loginHandler = await CreateLoginHandlerAsync(cancellationToken);
            var app = await CreateMsalApplicationAsync();
            var jeAccount = FindJeAccount(loginHandler, accountId);

            var authenticator = jeAccount is not null
                ? loginHandler.CreateAuthenticator(jeAccount, cancellationToken)
                : loginHandler.CreateAuthenticatorWithDefaultAccount(cancellationToken);

            authenticator.AddMsalOAuth(app, msal => msal.ClearSession());
            authenticator.AddXboxAuthSignout();
            authenticator.AddJESignout();

            await authenticator.ExecuteForLauncherAsync();
            await PersistAccountsFileAsync(cancellationToken);
        }
        catch
        {
            // Sign-out is best-effort; local registry removal still proceeds.
        }
    }

    private static JEGameAccount? FindJeAccount(JELoginHandler loginHandler, string? accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            return null;
        }

        foreach (var account in loginHandler.AccountManager.GetAccounts())
        {
            if (account is not JEGameAccount jeAccount)
            {
                continue;
            }

            var uuid = jeAccount.Profile?.UUID ?? jeAccount.Identifier;
            var username = jeAccount.Profile?.Username;
            if (string.Equals(uuid, accountId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(jeAccount.Identifier, accountId, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(username)
                    && string.Equals(username, accountId, StringComparison.OrdinalIgnoreCase)))
            {
                return jeAccount;
            }
        }

        return null;
    }

    private string? ResolvePreferredAccountId(LauncherSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.ActiveAccountId))
        {
            return settings.ActiveAccountId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(_currentAccount?.Id))
        {
            return _currentAccount.Id;
        }

        return _accounts.FirstOrDefault(account => account.IsActive)?.Id
               ?? _accounts.FirstOrDefault()?.Id;
    }

    private async Task<JELoginHandler> CreateLoginHandlerAsync(CancellationToken cancellationToken)
    {
        if (_loginHandler is not null)
        {
            return _loginHandler;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(appDataPaths.AccountsFilePath)!);
        await RestoreAccountsFileAsync(cancellationToken);

        _loginHandler = new JELoginHandlerBuilder()
            .WithAccountManager(appDataPaths.AccountsFilePath)
            .Build();
        return _loginHandler;
    }

    private void PublishRegistryPreview(string? preferredAccountId)
    {
        if (_accounts.Count == 0)
        {
            return;
        }

        // Don't clobber a live token session with a registry stub.
        if (_currentAccount is not null
            && !string.IsNullOrWhiteSpace(_currentAccount.MinecraftAccessToken))
        {
            return;
        }

        var preview = !string.IsNullOrWhiteSpace(preferredAccountId)
            ? _accounts.FirstOrDefault(account =>
                string.Equals(account.Id, preferredAccountId, StringComparison.OrdinalIgnoreCase))
            : _accounts.FirstOrDefault(account => account.IsActive) ?? _accounts.FirstOrDefault();

        if (preview is null || string.IsNullOrWhiteSpace(preview.Username))
        {
            return;
        }

        _currentAccount = preview with { IsActive = true };
        CurrentAccountChanged?.Invoke(this, _currentAccount);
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

    private async Task EnsureAccountRegistryLoadedAsync(
        LauncherSettings settings,
        CancellationToken cancellationToken)
    {
        if (_accounts.Count > 0)
        {
            return;
        }

        var registryBytes = await secureTokenStore.ReadAsync(AccountRegistrySecureKey, cancellationToken);
        if (registryBytes is null)
        {
            return;
        }

        var json = System.Text.Encoding.UTF8.GetString(registryBytes);
        var registry = System.Text.Json.JsonSerializer.Deserialize<AccountRegistry>(json);
        _accounts = (registry?.Accounts ?? [])
            .Select(account => account with
            {
                MinecraftAccessToken = string.Empty,
                IsActive = false
            })
            .ToList();

        // Settings ActiveAccountId wins over registry; never treat stripped tokens as a live session.
        var preferredId = !string.IsNullOrWhiteSpace(settings.ActiveAccountId)
            ? settings.ActiveAccountId
            : registry?.ActiveAccountId;
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            _accounts = _accounts
                .Select(account => account with
                {
                    IsActive = string.Equals(account.Id, preferredId, StringComparison.OrdinalIgnoreCase)
                })
                .ToList();
        }
    }

    private async Task UpsertAccountAsync(
        Account account,
        LauncherSettings settings,
        bool makeActive,
        CancellationToken cancellationToken)
    {
        await EnsureAccountRegistryLoadedAsync(settings, cancellationToken);
        _accounts = _accounts
            .Where(candidate => !string.Equals(candidate.Id, account.Id, StringComparison.OrdinalIgnoreCase))
            .Select(candidate => candidate with { IsActive = false })
            .ToList();
        _accounts.Insert(0, account with { IsActive = makeActive });
        _currentAccount = account with { IsActive = makeActive };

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
            ActiveAccountId = _currentAccount?.Id
                              ?? _accounts.FirstOrDefault(account => account.IsActive)?.Id,
            Accounts = _accounts
                .Select(account => account with
                {
                    MinecraftAccessToken = string.Empty
                })
                .ToList()
        };

        var json = System.Text.Json.JsonSerializer.Serialize(registry);
        await secureTokenStore.WriteAsync(
            AccountRegistrySecureKey,
            System.Text.Encoding.UTF8.GetBytes(json),
            cancellationToken);
    }

    private Task<IPublicClientApplication> CreateMsalApplicationAsync()
    {
        if (_msalApplication is not null)
        {
            return Task.FromResult(_msalApplication);
        }

        if (_msalApplicationTask is not null)
        {
            return _msalApplicationTask;
        }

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

        _msalApplicationTask = BuildAndCacheMsalApplicationAsync(clientId);
        return _msalApplicationTask;
    }

    private async Task<IPublicClientApplication> BuildAndCacheMsalApplicationAsync(string clientId)
    {
        var app = await MsalClientHelper.BuildApplicationWithCache(clientId);
        _msalApplication = app;
        return app;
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
