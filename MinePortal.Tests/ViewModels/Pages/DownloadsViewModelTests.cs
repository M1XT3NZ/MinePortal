using System.Reflection;

namespace MinePortal.Tests.ViewModels.Pages;

public sealed class DownloadsViewModelTests
{
    [Fact]
    public async Task Initialize_LoadsQueueAndHistory()
    {
        var queue = new List<DownloadTask>
        {
            new("q1", "Install Pack", 0.5, 10, 20, 1, DownloadStatus.Downloading, "Working")
        };
        var history = new List<DownloadHistoryEntry>
        {
            new("h1", "Old install", DownloadStatus.Completed, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow, "Done")
        };
        var viewModel = CreateViewModel(queue, history);

        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.Single(viewModel.Queue);
        Assert.Equal("Install Pack", viewModel.Queue[0].Name);
        Assert.Single(viewModel.History);
        Assert.Equal("Old install", viewModel.History[0].Name);
        Assert.True(viewModel.HasActiveDownloads);
        Assert.True(viewModel.HasHistory);
    }

    [Fact]
    public async Task Cancel_RequestsDownloadServiceCancel()
    {
        var cancelled = new List<string>();
        var queue = new List<DownloadTask>
        {
            new("q1", "Install Pack", 0.2, 1, 10, 1, DownloadStatus.Downloading, "Working")
        };
        var viewModel = CreateViewModel(queue, [], cancelledIds: cancelled);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        await viewModel.CancelCommand.ExecuteAsync(viewModel.Queue[0]);

        Assert.Equal(["q1"], cancelled);
    }

    [Fact]
    public async Task Initialize_WhenEmpty_ShowsIdleSummaryAndGlobalEmpty()
    {
        var viewModel = CreateViewModel([], []);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.True(viewModel.ShowGlobalEmpty);
        Assert.False(viewModel.HasActiveDownloads);
        Assert.False(viewModel.HasHistory);
        Assert.Contains("idle", viewModel.ActiveQueueSummary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Initialize_WithActiveQueue_ReportsActiveSummary()
    {
        var queue = new List<DownloadTask>
        {
            new("q1", "Install Pack", 0.5, 10, 20, 1, DownloadStatus.Downloading, "Working")
        };
        var viewModel = CreateViewModel(queue, []);
        await viewModel.InitializeCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasActiveDownloads);
        Assert.Contains("1 active", viewModel.ActiveQueueSummary, StringComparison.OrdinalIgnoreCase);
        Assert.False(viewModel.ShowGlobalEmpty);
    }

    [Fact]
    public async Task ClearHistory_ClearsPersistedHistory()
    {
        var history = new List<DownloadHistoryEntry>
        {
            new("h1", "Old install", DownloadStatus.Completed, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, "Done")
        };
        var viewModel = CreateViewModel([], history);
        await viewModel.InitializeCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasHistory);

        await viewModel.ClearHistoryCommand.ExecuteAsync(null);

        Assert.Empty(viewModel.History);
        Assert.False(viewModel.HasHistory);
    }

    private static DownloadsViewModel CreateViewModel(
        List<DownloadTask> queue,
        List<DownloadHistoryEntry> history,
        List<string>? cancelledIds = null)
    {
        var downloadService = CreateProxy<IDownloadService>((method, args) =>
        {
            if (method.Name is $"add_{nameof(IDownloadService.QueueChanged)}"
                or $"remove_{nameof(IDownloadService.QueueChanged)}"
                or $"add_{nameof(IDownloadService.HistoryChanged)}"
                or $"remove_{nameof(IDownloadService.HistoryChanged)}")
            {
                return null;
            }

            return method.Name switch
            {
                nameof(IDownloadService.GetQueueAsync) =>
                    Task.FromResult<IReadOnlyList<DownloadTask>>(queue.ToList()),
                nameof(IDownloadService.GetHistoryAsync) =>
                    Task.FromResult<IReadOnlyList<DownloadHistoryEntry>>(history.ToList()),
                nameof(IDownloadService.CancelAsync) => Cancel((string)args![0]!),
                nameof(IDownloadService.ClearHistoryAsync) => Clear(),
                _ => throw new NotSupportedException(method.Name)
            };
        });

        return new DownloadsViewModel(downloadService);

        Task Cancel(string id)
        {
            cancelledIds?.Add(id);
            return Task.CompletedTask;
        }

        Task Clear()
        {
            history.Clear();
            return Task.CompletedTask;
        }
    }

    private static T CreateProxy<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, TestDispatchProxy>();
        ((TestDispatchProxy)(object)proxy).Handler = handler;
        return proxy;
    }

    private class TestDispatchProxy : DispatchProxy
    {
        public required Func<MethodInfo, object?[]?, object?> Handler { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            Handler(targetMethod ?? throw new InvalidOperationException("Proxy method metadata was unavailable."), args);
    }
}
