namespace MinePortal.Models;

public sealed record Modpack(
    string Id,
    string Name,
    string Author,
    string Summary,
    string MinecraftVersion,
    string Category,
    long DownloadCount,
    bool IsInstalled,
    bool HasUpdate);
