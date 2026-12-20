using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Helpers;

namespace MinePortal.ViewModels.Pages;

public sealed partial class DownloadsViewModel(IDownloadService downloadService) : PageViewModelBase("Downloads"), IInitializableViewModel, IDisposable
{
    private bool _isSubscribed;
    private bool _subscribedToLanguageChanges;
    private bool _disposed;
    private bool _downloadFailureBaselineSet;
    private readonly HashSet<string> _reportedDownloadFailureIds = new(StringComparer.Ordinal);

    // Progress can be reported hundreds of times a second (asset installs, parallel mod downloads).
    // Coalesce those into at most one UI refresh per interval so the UI thread is never flooded.
    private static readonly TimeSpan QueueRefreshInterval = TimeSpan.FromMilliseconds(120);
    private int _queueRefreshScheduled;

    public ObservableCollection<DownloadTask> Queue { get; } = [];

    public ObservableCollection<DownloadTaskGroup> GroupedQueue { get; } = [];

    public ObservableCollection<DownloadHistoryEntry> History { get; } = [];

    public string CurrentSpeed => $"{Queue.Where(task => task.Status == DownloadStatus.Downloading).Sum(task => task.SpeedBytesPerSecond) / 1_000_000:0.0} MB/s";

    public bool HasActiveDownloads => Queue.Count > 0;

    public bool HasHistory => History.Count > 0;

    public bool ShowGlobalEmpty => !HasActiveDownloads && !HasHistory;

    public string ActiveQueueSummary => HasActiveDownloads
        ? GroupedQueue.Count == 1
            ? LocalizationLoader.Format("Downloads.QueueActiveOneGroup", "{0} active · 1 group", Queue.Count)
            : LocalizationLoader.Format(
                "Downloads.QueueActiveManyGroups",
                "{0} active · {1} groups",
                Queue.Count,
                GroupedQueue.Count)
        : LocalizationLoader.Get("Downloads.QueueIdle", "Queue is idle");

    [RelayCommand]
    private async Task InitializeAsync()
    {
        EnsureLanguageSubscription();
        if (!_isSubscribed)
        {
            downloadService.QueueChanged += OnQueueChanged;
            downloadService.HistoryChanged += OnHistoryChanged;
            _isSubscribed = true;
        }

        await RefreshQueueAsync();
        await RefreshHistoryAsync();
    }

    [RelayCommand]
    private async Task CancelAsync(DownloadTask? task)
    {
        if (task is null || !task.CanCancel)
        {
            return;
        }

        await downloadService.CancelAsync(task.Id);
    }

    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        await downloadService.ClearHistoryAsync();
        await RefreshHistoryAsync();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        LocalizationLoader.LanguageChanged -= OnLanguageChanged;
        _subscribedToLanguageChanges = false;
        if (_isSubscribed)
        {
            downloadService.QueueChanged -= OnQueueChanged;
            downloadService.HistoryChanged -= OnHistoryChanged;
            _isSubscribed = false;
        }
    }

    private void OnQueueChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _queueRefreshScheduled, 1) == 1)
        {
            return;
        }

        _ = RefreshQueueSoonAsync();
    }

    private async Task RefreshQueueSoonAsync()
    {
        await Task.Delay(QueueRefreshInterval).ConfigureAwait(false);
        // Clear the flag before reading the queue, so a change that lands during the refresh
        // schedules another one instead of being lost.
        Volatile.Write(ref _queueRefreshScheduled, 0);
        if (_disposed)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(RefreshQueueAsync);
    }

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.UIThread.InvokeAsync(RefreshHistoryAsync);
    }

    private async Task RefreshQueueAsync()
    {
        var latest = await downloadService.GetQueueAsync();
        SyncById(Queue, latest);
        SyncGroups(latest);
        OnPropertyChanged(nameof(CurrentSpeed));
        OnPropertyChanged(nameof(HasActiveDownloads));
        OnPropertyChanged(nameof(ShowGlobalEmpty));
        OnPropertyChanged(nameof(ActiveQueueSummary));
    }

    private async Task RefreshHistoryAsync()
    {
        History.Clear();
        foreach (var entry in await downloadService.GetHistoryAsync())
        {
            History.Add(entry);
        }

        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(ShowGlobalEmpty));
        NotifyDownloadFailures();
    }

    private void NotifyDownloadFailures()
    {
        foreach (var entry in History)
        {
            if (entry.Status != DownloadStatus.Failed)
            {
                continue;
            }

            if (!_reportedDownloadFailureIds.Add(entry.Id))
            {
                continue;
            }

            if (!_downloadFailureBaselineSet)
            {
                continue;
            }

            var message = string.IsNullOrWhiteSpace(entry.Summary)
                ? $"Download failed: {entry.Name}"
                : entry.Summary;
            ReportError(message);
        }

        _downloadFailureBaselineSet = true;
    }

    // Update rows in place (only changed tasks are replaced) instead of clearing and re-adding,
    // so progress ticks don't tear down and recreate every row's visuals.
    private void SyncGroups(IReadOnlyList<DownloadTask> latest)
    {
        var desired = latest
            .GroupBy(task => task.Category)
            .OrderBy(group => CategorySortOrder(group.Key))
            .Select(group => (Category: group.Key, Tasks: group.ToList()))
            .ToList();

        var sameShape = GroupedQueue.Count == desired.Count
                        && GroupedQueue
                            .Zip(desired)
                            .All(pair => pair.First.Category == pair.Second.Category
                                         && pair.First.Tasks is ObservableCollection<DownloadTask>
                                         && pair.First.Tasks.Count == pair.Second.Tasks.Count);
        if (!sameShape)
        {
            GroupedQueue.Clear();
            foreach (var (category, tasks) in desired)
            {
                GroupedQueue.Add(new DownloadTaskGroup(category, new ObservableCollection<DownloadTask>(tasks)));
            }

            return;
        }

        for (var i = 0; i < desired.Count; i++)
        {
            SyncById((ObservableCollection<DownloadTask>)GroupedQueue[i].Tasks, desired[i].Tasks);
        }
    }

    private static void SyncById(ObservableCollection<DownloadTask> target, IReadOnlyList<DownloadTask> source)
    {
        var sourceIds = source.Select(task => task.Id).ToHashSet(StringComparer.Ordinal);
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!sourceIds.Contains(target[i].Id))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            if (i >= target.Count || target[i].Id != item.Id)
            {
                var existingIndex = -1;
                for (var j = i + 1; j < target.Count; j++)
                {
                    if (target[j].Id == item.Id)
                    {
                        existingIndex = j;
                        break;
                    }
                }

                if (existingIndex < 0)
                {
                    target.Insert(i, item);
                    continue;
                }

                target.Move(existingIndex, i);
            }

            if (!Equals(target[i], item))
            {
                target[i] = item;
            }
        }
    }

    private static int CategorySortOrder(string category) => category switch
    {
        "Installs" => 0,
        "Updates" => 1,
        "Repairs" => 2,
        "Java" => 3,
        "Assets" => 4,
        _ => 5
    };

    private void EnsureLanguageSubscription()
    {
        if (_subscribedToLanguageChanges)
        {
            return;
        }

        _subscribedToLanguageChanges = true;
        LocalizationLoader.LanguageChanged += OnLanguageChanged;
        RefreshLocalizedChrome();
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLocalizedChrome();

    private void RefreshLocalizedChrome() => OnPropertyChanged(nameof(ActiveQueueSummary));
}
