using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MinePortal.ViewModels;

namespace MinePortal.Views;

public partial class ModpacksView : InitializableUserControl
{
    private ScrollViewer? _resultsScrollViewer;

    public ModpacksView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(AttachScrollListener, DispatcherPriority.Loaded);
        DetachedFromVisualTree += (_, _) => DetachScrollListener();
        ModpackResultsList.TemplateApplied += (_, _) => AttachScrollListener();
    }

    private void OnSearchQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not ModpacksViewModel viewModel)
        {
            return;
        }

        // Enter runs immediately (cancels debounce) via SearchCommand → SearchNowAsync.
        if (viewModel.SearchCommand.CanExecute(null))
        {
            viewModel.SearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void AttachScrollListener()
    {
        DetachScrollListener();
        _resultsScrollViewer = ModpackResultsList.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (_resultsScrollViewer is null)
        {
            return;
        }

        _resultsScrollViewer.ScrollChanged += OnResultsScrollChanged;
    }

    private void DetachScrollListener()
    {
        if (_resultsScrollViewer is null)
        {
            return;
        }

        _resultsScrollViewer.ScrollChanged -= OnResultsScrollChanged;
        _resultsScrollViewer = null;
    }

    private void OnResultsScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer scrollViewer
            || DataContext is not ModpacksViewModel viewModel)
        {
            return;
        }

        var extent = scrollViewer.Extent.Height;
        var viewport = scrollViewer.Viewport.Height;
        if (extent <= viewport)
        {
            return;
        }

        var remaining = extent - scrollViewer.Offset.Y - viewport;
        if (remaining <= 180)
        {
            viewModel.RequestLoadMoreIfNeeded();
        }
    }
}
