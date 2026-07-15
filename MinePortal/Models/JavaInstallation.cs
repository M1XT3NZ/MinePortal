namespace MinePortal.Models;

public sealed record JavaInstallation(
    string Path,
    string Version,
    int MajorVersion,
    bool IsBundled,
    bool IsRecommended);
