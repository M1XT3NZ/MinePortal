namespace MinePortal.Models.Java;

public sealed record JavaInstallation(
    string Path,
    string Version,
    int MajorVersion,
    bool IsBundled,
    bool IsRecommended);
