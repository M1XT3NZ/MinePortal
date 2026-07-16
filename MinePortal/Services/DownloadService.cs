using MinePortal.Models;

namespace MinePortal.Services;

public sealed class DownloadService : IDownloadService, ILauncherDownloadReporter
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DownloadOperationState> _operations = [];

    public event EventHandler? QueueChanged;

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

    public DownloadOperationHandle StartOperation(
        string name,
        string logMessage,
        CancellationToken cancellationToken = default)
    {
        var operationId = Guid.NewGuid().ToString("N");
        var cancellationSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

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
                cancellationSource);
        }

        NotifyChanged();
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
        NotifyChanged();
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

        NotifyChanged();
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

        NotifyChanged();
    }

    public void CompleteOperation(string operationId, string logMessage)
    {
        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation))
            {
                return;
            }

            if (!operation.Task.CanCancel)
            {
                operation.CancellationSource.Dispose();
                return;
            }

            operation.Task = operation.Task with
            {
                Progress = 1,
                SpeedBytesPerSecond = 0,
                Status = DownloadStatus.Completed,
                LogMessage = logMessage
            };
            operation.UpdatedAt = DateTimeOffset.UtcNow;
            operation.CancellationSource.Dispose();
        }

        NotifyChanged();
    }

    public void FailOperation(string operationId, string logMessage)
    {
        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation))
            {
                return;
            }

            if (!operation.Task.CanCancel)
            {
                operation.CancellationSource.Dispose();
                return;
            }

            operation.Task = operation.Task with
            {
                SpeedBytesPerSecond = 0,
                Status = DownloadStatus.Failed,
                LogMessage = logMessage
            };
            operation.UpdatedAt = DateTimeOffset.UtcNow;
            operation.CancellationSource.Dispose();
        }

        NotifyChanged();
    }

    public void CancelOperation(string operationId, string logMessage)
    {
        lock (_gate)
        {
            if (!_operations.TryGetValue(operationId, out var operation))
            {
                return;
            }

            operation.Task = operation.Task with
            {
                SpeedBytesPerSecond = 0,
                Status = DownloadStatus.Cancelled,
                LogMessage = logMessage
            };
            operation.UpdatedAt = DateTimeOffset.UtcNow;
            operation.CancellationSource.Dispose();
        }

        NotifyChanged();
    }

    private void NotifyChanged()
    {
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class DownloadOperationState(
        DownloadTask task,
        CancellationTokenSource cancellationSource)
    {
        public DownloadTask Task { get; set; } = task;

        public CancellationTokenSource CancellationSource { get; } = cancellationSource;

        public long LastProgressedBytes { get; set; }

        public DateTimeOffset LastByteSampleAt { get; set; } = DateTimeOffset.UtcNow;

        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    }
}
