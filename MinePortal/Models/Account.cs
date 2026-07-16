namespace MinePortal.Models;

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
}
