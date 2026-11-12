namespace MinePortal.Models.Launch;

public sealed record LaunchProcessResult(
    string InstanceId,
    string InstanceName,
    int ExitCode,
    string LogPath,
    DateTimeOffset StartedAt,
    TimeSpan Duration);
