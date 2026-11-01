namespace MinePortal.Models.Launch;

public sealed record LaunchLogInfo(
    string Path,
    DateTimeOffset LastModified,
    long SizeBytes);
