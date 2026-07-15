using MinePortal.Models;

namespace MinePortal.Services;

public sealed class CurseForgeService : ICurseForgeService
{
    private static readonly IReadOnlyList<Modpack> Modpacks =
    [
        new("cf-prominence", "Prominence II RPG", "LunaPixel Studios", "Exploration, RPG progression, bosses, quests, and modern performance defaults.", "1.20.1", "Adventure", 2_430_000, false, false),
        new("cf-all-the-mods", "All the Mods 10", "ATM Team", "A large kitchen-sink pack for players who want every major tech and magic route.", "1.21.1", "Kitchen Sink", 5_820_000, true, true),
        new("cf-vault-hunters", "Vault Hunters", "Iskall85Team", "A progression-focused action RPG modpack built around vault runs and loot.", "1.18.2", "RPG", 4_175_000, false, false),
        new("cf-better-mc", "Better MC", "SHXRKIE", "Vanilla-plus exploration with structures, dimensions, mobs, and quality-of-life mods.", "1.20.1", "Vanilla+", 10_900_000, true, false)
    ];

    public Task<IReadOnlyList<Modpack>> SearchModpacksAsync(string query, string? category, CancellationToken cancellationToken = default)
    {
        var results = Modpacks
            .Where(pack => string.IsNullOrWhiteSpace(query) || pack.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(pack => string.IsNullOrWhiteSpace(category) || category == "All" || pack.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return Task.FromResult<IReadOnlyList<Modpack>>(results);
    }
}

public sealed class AuthenticationService : IAuthenticationService
{
    private Account? _currentAccount = new(
        "local-preview-account",
        "StevePreview",
        "steve@example.com",
        null,
        true);

    public event EventHandler<Account?>? CurrentAccountChanged;

    public Task<Account?> GetCurrentAccountAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_currentAccount);
    }

    public Task<Account> LoginWithMicrosoftAsync(CancellationToken cancellationToken = default)
    {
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

public sealed class JavaService : IJavaService
{
    public Task<IReadOnlyList<JavaInstallation>> FindInstallationsAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<JavaInstallation> installations =
        [
            new("/usr/bin/java", "Java 21", 21, false, true),
            new("/Library/Java/JavaVirtualMachines/temurin-17.jdk/Contents/Home/bin/java", "Java 17", 17, false, false)
        ];

        return Task.FromResult(installations);
    }
}
