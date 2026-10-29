using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.ViewModels;

public sealed partial class DownloadsViewModel(IDownloadService downloadService) : PageViewModelBase("Downloads"), IInitializableViewModel
{
    private bool _isSubscribed;

    public ObservableCollection<DownloadTask> Queue { get; } = [];

    public ObservableCollection<DownloadHistoryEntry> History { get; } = [];

    public string CurrentSpeed => $"{Queue.Where(task => task.Status == DownloadStatus.Downloading).Sum(task => task.SpeedBytesPerSecond) / 1_000_000:0.0} MB/s";

    public bool HasActiveDownloads => Queue.Count > 0;

    public bool HasHistory => History.Count > 0;

    [RelayCommand]
    private async Task InitializeAsync()
    {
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

        OnPropertyChanged(nameof(CurrentSpeed));
        OnPropertyChanged(nameof(HasActiveDownloads));
    }

    private async Task RefreshHistoryAsync()
    {
        History.Clear();
        foreach (var entry in await downloadService.GetHistoryAsync())
        {
            History.Add(entry);
        }

        OnPropertyChanged(nameof(HasHistory));
    }
}
