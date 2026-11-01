namespace MinePortal.Models;

public sealed record LaunchLogInfo(
    string Path,
    DateTimeOffset LastModified,
    long SizeBytes);
