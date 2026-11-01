namespace MinePortal.Models.Downloads;

public sealed record DownloadHistoryEntry(
    string Id,
    string Name,
    DownloadStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    string Summary,
    long BytesDownloaded = 0,
    long TotalBytes = 0)
{
    public string StatusLabel => Status.ToString();

    public string CompletedAtLabel => CompletedAt.ToLocalTime().ToString("g");

    public string SizeLabel
    {
        get
        {
            if (TotalBytes <= 0 && BytesDownloaded <= 0)
            {
                return string.Empty;
            }

            var bytes = TotalBytes > 0 ? TotalBytes : BytesDownloaded;
            return FormatSize(bytes);
        }
    }

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var size = (double)bytes;
        var unitIndex = 0;
        while (size >= 1024 && unitIndex < units.Length - 1)
        {
            size /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{size:0} {units[unitIndex]}"
            : $"{size:0.#} {units[unitIndex]}";
    }
}

public sealed class DownloadHistoryDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public List<DownloadHistoryEntry> Entries { get; set; } = [];
}
