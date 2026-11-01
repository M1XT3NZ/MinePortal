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
        _ = Dispatcher.UIThread.InvokeAsync(RefreshQueueAsync);
    }

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.UIThread.InvokeAsync(RefreshHistoryAsync);
    }

    private async Task RefreshQueueAsync()
    {
        Queue.Clear();
        foreach (var task in await downloadService.GetQueueAsync())
        {
            Queue.Add(task);
        }

        RebuildGroups();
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

    private void RebuildGroups()
    {
        GroupedQueue.Clear();
        foreach (var group in Queue
                     .GroupBy(task => task.Category)
                     .OrderBy(group => CategorySortOrder(group.Key))
                     .Select(group => new DownloadTaskGroup(group.Key, group.ToList())))
        {
            GroupedQueue.Add(group);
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
