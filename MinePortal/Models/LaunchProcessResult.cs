namespace MinePortal.Models;

public sealed record LaunchProcessResult(
    string InstanceId,
    string InstanceName,
    int ExitCode,
    string LogPath);
