using MinePortal.Models;

namespace MinePortal.Services;

public sealed class AuthenticationService : IAuthenticationService
{
    private Account? _currentAccount = new(
        "local-preview-account",
        "StevePreview",
        "steve@example.com",
        null,
        true);

    public event EventHandler<Account?>? CurrentAccountChanged;

    public event EventHandler<string>? AuthenticationStatusChanged;

    public Account? CurrentAccount => _currentAccount;

    public Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_currentAccount);
    }

    public Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Account> accounts = _currentAccount is null ? [] : [_currentAccount];
        return Task.FromResult(accounts);
    }

    public Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default)
    {
        AuthenticationStatusChanged?.Invoke(this, "Using preview authentication.");
        _currentAccount = new Account("microsoft-demo-account", "AlexPortal", "alex@example.com", null, true);
        CurrentAccountChanged?.Invoke(this, _currentAccount);
        return Task.FromResult(_currentAccount);
    }

    public Task SetActiveAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        if (_currentAccount is null || _currentAccount.Id != accountId)
        {
            throw new InvalidOperationException("Preview account was not found.");
        }

        return Task.CompletedTask;
    }

    public Task RemoveAccountAsync(string accountId, CancellationToken cancellationToken = default)
    {
        if (_currentAccount?.Id == accountId)
        {
            _currentAccount = null;
            CurrentAccountChanged?.Invoke(this, null);
        }

        return Task.CompletedTask;
    }

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        _currentAccount = null;
        CurrentAccountChanged?.Invoke(this, null);
        return Task.CompletedTask;
    }
}
