namespace MinePortal.Services.Abstractions.Downloads;

public interface IDownloadService
{
    event EventHandler? QueueChanged;

    event EventHandler? HistoryChanged;

    Task<IReadOnlyList<DownloadTask>> GetQueueAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DownloadHistoryEntry>> GetHistoryAsync(CancellationToken cancellationToken = default);

    Task ClearHistoryAsync(CancellationToken cancellationToken = default);

    Task CancelAsync(string taskId, CancellationToken cancellationToken = default);
}
