using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MinePortal.ViewModels;

namespace MinePortal.Views;

public partial class InstanceDetailView : InitializableUserControl
{
    private InstanceDetailViewModel? _subscribedViewModel;
    private bool _pendingNavigate;

    public InstanceDetailView()
    {
        InitializeComponent();
        OverviewWebView.NavigationStarted += OverviewWebView_OnNavigationStarted;
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) =>
        {
            if (_pendingNavigate && _subscribedViewModel is not null)
            {
                NavigateOverview(_subscribedViewModel.OverviewDocumentPath);
            }
        };
        DetachedFromVisualTree += (_, _) => Unsubscribe();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        Unsubscribe();
        if (DataContext is InstanceDetailViewModel viewModel)
        {
            _subscribedViewModel = viewModel;
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            NavigateOverview(viewModel.OverviewDocumentPath);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InstanceDetailViewModel.OverviewDocumentPath)
            && sender is InstanceDetailViewModel viewModel)
        {
            Dispatcher.UIThread.Post(() => NavigateOverview(viewModel.OverviewDocumentPath));
        }
    }

    private void OverviewWebView_OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs args)
    {
        if (args.Request is not Uri uri || !uri.IsAbsoluteUri)
        {
            return;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return;
        }

        args.Cancel = true;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Opening the system browser is best-effort.
        }
    }

    private void NavigateOverview(string? documentPath)
    {
        if (string.IsNullOrWhiteSpace(documentPath) || !File.Exists(documentPath))
        {
            return;
        }

        try
        {
            var fullPath = Path.GetFullPath(documentPath);
            var uri = new Uri(fullPath, UriKind.Absolute);
            OverviewWebView.Navigate(uri);
            _pendingNavigate = false;

            // Retry once if the native host was not ready yet.
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (this.IsAttachedToVisualTree())
                    {
                        OverviewWebView.Navigate(uri);
                    }
                }
                catch
                {
                    _pendingNavigate = true;
                }
            }, DispatcherPriority.Background);
        }
        catch
        {
            _pendingNavigate = true;
        }
    }

    private void Unsubscribe()
    {
        if (_subscribedViewModel is null)
        {
            return;
        }

        _subscribedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _subscribedViewModel = null;
    }
}
