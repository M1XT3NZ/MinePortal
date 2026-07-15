namespace MinePortal.Models;

public sealed record Account(
    string Id,
    string Username,
    string Email,
    string? SkinImagePath,
    bool IsActive);
