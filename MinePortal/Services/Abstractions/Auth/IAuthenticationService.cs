namespace MinePortal.Services.Abstractions.Auth;

public interface IAuthenticationService
{
    event EventHandler<Account?>? CurrentAccountChanged;

    event EventHandler<string>? AuthenticationStatusChanged;

    /// <summary>Last known account for UI (may lack a live token until silent restore finishes).</summary>
    Account? CurrentAccount { get; }

    Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Account>> GetAccountsAsync(CancellationToken cancellationToken = default);

    Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default);

    Task SetActiveAccountAsync(string accountId, CancellationToken cancellationToken = default);

    Task RemoveAccountAsync(string accountId, CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);
}
