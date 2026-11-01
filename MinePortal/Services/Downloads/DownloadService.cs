using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class DownloadService(
    IJsonFileStore jsonFileStore,
    IAppDataPaths appDataPaths) : IDownloadService, ILauncherDownloadReporter
{
    public const int MaxHistoryEntries = 100;

    private readonly object _gate = new();
    private readonly SemaphoreSlim _historyGate = new(1, 1);
    private readonly Dictionary<string, DownloadOperationState> _operations = [];
    private readonly List<DownloadHistoryEntry> _history = [];
    private bool _historyLoaded;

    public event EventHandler? QueueChanged;

    public event EventHandler? HistoryChanged;

    public Task<IReadOnlyList<DownloadTask>> GetQueueAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<DownloadTask>>(
                _operations.Values
                    .OrderByDescending(operation => operation.UpdatedAt)
                    .Select(operation => operation.Task)
                    .ToList());
        }
    }

    public async Task<IReadOnlyList<DownloadHistoryEntry>> GetHistoryAsync(CancellationToken cancellationToken = default)
    {
        await EnsureHistoryLoadedAsync(cancellationToken);

        lock (_gate)
        {
            return _history.ToList();
        }
    }

    public async Task ClearHistoryAsync(CancellationToken cancellationToken = default)
    {
        await EnsureHistoryLoadedAsync(cancellationToken);
        await _historyGate.WaitAsync(cancellationToken);
        try
        {
            lock (_gate)
            {
                _history.Clear();
            }

            await jsonFileStore.WriteAsync(
                appDataPaths.DownloadHistoryFilePath,
                new DownloadHistoryDocument
                {
                    SchemaVersion = DownloadHistoryDocument.CurrentSchemaVersion,
                    Entries = []
                },
                cancellationToken);
        }
        finally
        {
            _historyGate.Release();
        }

        NotifyHistoryChanged();
    }

    public DownloadOperationHandle StartOperation(
        string name,
        string logMessage,
        CancellationToken cancellationToken = default,
        bool persistToHistory = false)
    {
        var operationId = Guid.NewGuid().ToString("N");
        var cancellationSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var startedAt = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            _operations[operationId] = new DownloadOperationState(
                new DownloadTask(
                    operationId,
                    name,
                    0,
                    0,
                    0,
                    0,
                    DownloadStatus.Downloading,
                    logMessage),
                cancellationSource,
                persistToHistory,
                startedAt);
        }

        NotifyQueueChanged();
        return new DownloadOperationHandle(operationId, cancellationSource.Token);
    }

    public Task CancelAsync(string taskId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellationTokenSource? cancellationSource = null;

        lock (_gate)
        {
            if (!_operations.TryGetValue(taskId, out var operation) || !operation.Task.CanCancel)
            {
                return Task.CompletedTask;
            }

            operation.Task = operation.Task with
            {
                SpeedBytesPerSecond = 0,
                Status = DownloadStatus.Cancelled,
                LogMessage = "Cancellation requested."
            };
            operation.UpdatedAt = DateTimeOffset.UtcNow;
            cancellationSource = operation.CancellationSource;
        }

        cancellationSource.Cancel();
        NotifyQueueChanged();
        return Task.CompletedTask;
    }

    public void ReportTaskProgress(string operationId, string name, int progressedTasks, int totalTasks, string logMessage)
    {
        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation) || !operation.Task.CanCancel)
            {
                return;
            }

            var task = operation.Task;
            var progress = totalTasks > 0
                ? Math.Clamp((double)progressedTasks / totalTasks, 0, 1)
                : task.Progress;

            operation.Task = task with
            {
                Name = string.IsNullOrWhiteSpace(name) ? task.Name : name,
                Progress = progress,
                Status = DownloadStatus.Downloading,
                LogMessage = logMessage
            };
            operation.UpdatedAt = DateTimeOffset.UtcNow;
        }

        NotifyQueueChanged();
    }

    public void ReportByteProgress(string operationId, long progressedBytes, long totalBytes)
    {
        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation) || !operation.Task.CanCancel)
            {
                return;
            }

            var now = DateTimeOffset.UtcNow;
            var elapsedSeconds = Math.Max(0.001, (now - operation.LastByteSampleAt).TotalSeconds);
            var speed = Math.Max(0, (progressedBytes - operation.LastProgressedBytes) / elapsedSeconds);
            var progress = totalBytes > 0
                ? Math.Clamp((double)progressedBytes / totalBytes, 0, 1)
                : operation.Task.Progress;

            operation.Task = operation.Task with
            {
                Progress = progress,
                BytesDownloaded = progressedBytes,
                TotalBytes = totalBytes,
                SpeedBytesPerSecond = speed,
                Status = DownloadStatus.Downloading
            };
            operation.LastProgressedBytes = progressedBytes;
            operation.LastByteSampleAt = now;
            operation.UpdatedAt = now;
        }

        NotifyQueueChanged();
    }

    public void CompleteOperation(string operationId, string logMessage)
    {
        FinalizeOperation(operationId, DownloadStatus.Completed, logMessage, requireCancellable: true);
    }

    public void FailOperation(string operationId, string logMessage)
    {
        FinalizeOperation(operationId, DownloadStatus.Failed, logMessage, requireCancellable: true);
    }

    public void CancelOperation(string operationId, string logMessage)
    {
        FinalizeOperation(operationId, DownloadStatus.Cancelled, logMessage, requireCancellable: false);
    }

    private void FinalizeOperation(
        string operationId,
        DownloadStatus status,
        string logMessage,
        bool requireCancellable)
    {
        DownloadHistoryEntry? historyEntry = null;

        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation))
            {
                return;
            }

            if (requireCancellable && !operation.Task.CanCancel)
            {
                // Soft-cancelled ops stay until CancelOperation finalizes them.
                operation.CancellationSource.Dispose();
                return;
            }

            var completedAt = DateTimeOffset.UtcNow;
            var task = operation.Task with
            {
                Progress = status == DownloadStatus.Completed ? 1 : operation.Task.Progress,
                SpeedBytesPerSecond = 0,
                Status = status,
                LogMessage = logMessage
            };

            if (operation.PersistToHistory)
            {
                historyEntry = new DownloadHistoryEntry(
                    task.Id,
                    task.Name,
                    status,
                    operation.StartedAt,
                    completedAt,
                    logMessage,
                    task.BytesDownloaded,
                    task.TotalBytes);
            }

            operation.CancellationSource.Dispose();
            _operations.Remove(operationId);
        }

        NotifyQueueChanged();

        if (historyEntry is not null)
        {
            _ = AppendHistoryAsync(historyEntry);
        }
    }

    private async Task AppendHistoryAsync(DownloadHistoryEntry historyEntry)
    {
        try
        {
            await EnsureHistoryLoadedAsync(CancellationToken.None);
            await _historyGate.WaitAsync();
            try
            {
                List<DownloadHistoryEntry> snapshot;
                lock (_gate)
                {
                    if (_history.All(entry => entry.Id != historyEntry.Id))
                    {
                        _history.Insert(0, historyEntry);
                    }

                    while (_history.Count > MaxHistoryEntries)
                    {
                        _history.RemoveAt(_history.Count - 1);
                    }

                    snapshot = _history.ToList();
                }

                await jsonFileStore.WriteAsync(
                    appDataPaths.DownloadHistoryFilePath,
                    new DownloadHistoryDocument
                    {
                        SchemaVersion = DownloadHistoryDocument.CurrentSchemaVersion,
                        Entries = snapshot
                    },
                    CancellationToken.None);
            }
            finally
            {
                _historyGate.Release();
            }

            NotifyHistoryChanged();
        }
        catch
        {
            // History persistence failures must not interrupt download completion.
        }
    }

    private async Task EnsureHistoryLoadedAsync(CancellationToken cancellationToken)
    {
        if (_historyLoaded)
        {
            return;
        }

        await _historyGate.WaitAsync(cancellationToken);
        try
        {
            if (_historyLoaded)
            {
                return;
            }

            var document = await jsonFileStore.ReadAsync(
                appDataPaths.DownloadHistoryFilePath,
                () => new DownloadHistoryDocument(),
                cancellationToken);

            lock (_gate)
            {
                var pending = _history.ToList();
                _history.Clear();
                _history.AddRange(
                    document.Entries
                        .Where(entry => !string.IsNullOrWhiteSpace(entry.Id)));

                foreach (var entry in pending.AsEnumerable().Reverse())
                {
                    if (_history.All(existing => existing.Id != entry.Id))
                    {
                        _history.Insert(0, entry);
                    }
                }

                while (_history.Count > MaxHistoryEntries)
                {
                    _history.RemoveAt(_history.Count - 1);
                }

                _historyLoaded = true;
            }
        }
        finally
        {
            _historyGate.Release();
        }
    }

    private void NotifyQueueChanged()
    {
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyHistoryChanged()
    {
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class DownloadOperationState(
        DownloadTask task,
        CancellationTokenSource cancellationSource,
        bool persistToHistory,
        DateTimeOffset startedAt)
    {
        public DownloadTask Task { get; set; } = task;

        public CancellationTokenSource CancellationSource { get; } = cancellationSource;

        public bool PersistToHistory { get; } = persistToHistory;

        public DateTimeOffset StartedAt { get; } = startedAt;

        public long LastProgressedBytes { get; set; }

        public DateTimeOffset LastByteSampleAt { get; set; } = startedAt;

        public DateTimeOffset UpdatedAt { get; set; } = startedAt;
    }
}
