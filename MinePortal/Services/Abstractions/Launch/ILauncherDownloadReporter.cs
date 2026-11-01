namespace MinePortal.Services.Abstractions.Launch;

public readonly record struct DownloadOperationHandle(string Id, CancellationToken CancellationToken);

public interface ILauncherDownloadReporter
{
    DownloadOperationHandle StartOperation(
        string name,
        string logMessage,
        CancellationToken cancellationToken = default,
        bool persistToHistory = false);

    void ReportTaskProgress(string operationId, string name, int progressedTasks, int totalTasks, string logMessage);

    void ReportByteProgress(string operationId, long progressedBytes, long totalBytes);

    void CompleteOperation(string operationId, string logMessage);

    void FailOperation(string operationId, string logMessage);

    void CancelOperation(string operationId, string logMessage);
}
