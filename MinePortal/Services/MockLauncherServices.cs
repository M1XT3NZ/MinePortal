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

    public Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_currentAccount);
    }

    public Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default)
    {
        AuthenticationStatusChanged?.Invoke(this, "Using preview authentication.");
        _currentAccount = new Account("microsoft-demo-account", "AlexPortal", "alex@example.com", null, true);
        CurrentAccountChanged?.Invoke(this, _currentAccount);
        return Task.FromResult(_currentAccount);
    }

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        _currentAccount = null;
        CurrentAccountChanged?.Invoke(this, null);
        return Task.CompletedTask;
    }
}
