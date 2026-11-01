namespace MinePortal.Models.Auth;

public sealed record Account(
    string Id,
    string Username,
    string Email,
    string? SkinImagePath,
    bool IsActive)
{
    public string MinecraftAccessToken { get; init; } = string.Empty;

    public string Xuid { get; init; } = string.Empty;

    public DateTimeOffset MinecraftAccessTokenExpiresAt { get; init; }

    /// <summary>True when registry preview is shown but silent MSAL restore failed.</summary>
    public bool NeedsReauthentication { get; init; }
}
