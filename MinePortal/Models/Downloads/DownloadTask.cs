namespace MinePortal.Models.Downloads;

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

    public string Category
    {
        get
        {
            var name = Name ?? string.Empty;
            if (name.StartsWith("Install ", StringComparison.OrdinalIgnoreCase)
                || name.Contains(" install", StringComparison.OrdinalIgnoreCase))
            {
                return "Installs";
            }

            if (name.StartsWith("Update ", StringComparison.OrdinalIgnoreCase))
            {
                return "Updates";
            }

            if (name.StartsWith("Repair ", StringComparison.OrdinalIgnoreCase))
            {
                return "Repairs";
            }

            if (name.Contains("Java", StringComparison.OrdinalIgnoreCase))
            {
                return "Java";
            }

            if (name.Contains("Launch", StringComparison.OrdinalIgnoreCase)
                || name.Contains("metadata", StringComparison.OrdinalIgnoreCase)
                || name.Contains("asset", StringComparison.OrdinalIgnoreCase))
            {
                return "Assets";
            }

            return "Other";
        }
    }
}

public sealed record DownloadTaskGroup(string Category, IReadOnlyList<DownloadTask> Tasks)
{
    public string HeaderLabel => $"{Category} ({Tasks.Count})";
}
