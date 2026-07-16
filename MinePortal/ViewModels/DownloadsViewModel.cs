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

    public string CurrentSpeed => $"{Queue.Where(task => task.Status == DownloadStatus.Downloading).Sum(task => task.SpeedBytesPerSecond) / 1_000_000:0.0} MB/s";

    public string Logs => string.Join(Environment.NewLine, Queue.Select(task => $"[{task.Status}] {task.Name}: {task.LogMessage}"));

    [RelayCommand]
    private async Task InitializeAsync()
    {
        if (!_isSubscribed)
        {
            downloadService.QueueChanged += OnQueueChanged;
            _isSubscribed = true;
        }

        await RefreshAsync();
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

    private void OnQueueChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.UIThread.InvokeAsync(RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        Queue.Clear();
        foreach (var task in await downloadService.GetQueueAsync())
        {
            Queue.Add(task);
        }

        OnPropertyChanged(nameof(CurrentSpeed));
        OnPropertyChanged(nameof(Logs));
    }
}
