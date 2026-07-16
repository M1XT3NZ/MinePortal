namespace MinePortal.Models;

public enum DownloadStatus
{
    Queued,
    Downloading,
    Paused,
    Completed,
    Failed,
    Cancelled
}

public sealed record DownloadTask(
    string Id,
    string Name,
    double Progress,
    long BytesDownloaded,
    long TotalBytes,
    double SpeedBytesPerSecond,
    DownloadStatus Status,
    string? LogMessage)
{
    public bool CanCancel => Status is DownloadStatus.Queued or DownloadStatus.Downloading;
}
