using System.ComponentModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MinePortal.Helpers;
using MinePortal.ViewModels.Pages;

namespace MinePortal.Views.Pages;

public partial class InstanceDetailView : InitializableUserControl
{
    private InstanceDetailViewModel? _subscribedViewModel;
    private bool _pendingNavigate;

    public InstanceDetailView()
    {
        InitializeComponent();
        WebViewEnvironmentConfigurator.Configure(OverviewWebView, OnWebViewInitializationFailed);
        OverviewWebView.NavigationStarted += OverviewWebView_OnNavigationStarted;
        OverviewWebView.AdapterCreated += OverviewWebView_OnAdapterCreated;
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) =>
        {
            // The page is cached and re-attached without a new DataContext; re-subscribe here.
            if (_subscribedViewModel is null && DataContext is InstanceDetailViewModel viewModel)
            {
                Subscribe(viewModel);
                return;
            }

            if (_pendingNavigate && _subscribedViewModel is not null)
            {
                NavigateOverview(_subscribedViewModel.OverviewHtml);
            }
        };
        DetachedFromVisualTree += (_, _) => Unsubscribe();
    }

    private void OnWebViewInitializationFailed() => UsePlainFallback(_subscribedViewModel?.OverviewHtml);

    private void UsePlainFallback(string? html)
    {
        if (_subscribedViewModel is null)
        {
            return;
        }

        _subscribedViewModel.ShowOverviewPlainFallback = true;
        if (string.IsNullOrWhiteSpace(_subscribedViewModel.OverviewPlainText) && !string.IsNullOrWhiteSpace(html))
        {
            _subscribedViewModel.OverviewPlainText = OverviewHtmlDocument.ToPlainText(html);
        }
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        Unsubscribe();
        if (DataContext is InstanceDetailViewModel viewModel)
        {
            Subscribe(viewModel);
        }
    }

    private void Subscribe(InstanceDetailViewModel viewModel)
    {
        _subscribedViewModel = viewModel;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        NavigateOverview(viewModel.OverviewHtml);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not InstanceDetailViewModel viewModel)
        {
            return;
        }

        if (e.PropertyName is nameof(InstanceDetailViewModel.OverviewHtml)
            or nameof(InstanceDetailViewModel.OverviewDocumentPath))
        {
            Dispatcher.UIThread.Post(() => NavigateOverview(viewModel.OverviewHtml));
        }

        if (e.PropertyName is nameof(InstanceDetailViewModel.IsScreenshotLightboxOpen)
            && viewModel.IsScreenshotLightboxOpen)
        {
            Dispatcher.UIThread.Post(
                () => ScreenshotLightboxOverlay.Focus(),
                DispatcherPriority.Loaded);
        }
    }

    private void OnScreenshotLightboxKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not InstanceDetailViewModel viewModel || !viewModel.IsScreenshotLightboxOpen)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                if (viewModel.CloseScreenshotLightboxCommand.CanExecute(null))
                {
                    viewModel.CloseScreenshotLightboxCommand.Execute(null);
                    e.Handled = true;
                }

                break;
            case Key.Left:
                if (viewModel.LightboxPreviousCommand.CanExecute(null))
                {
                    viewModel.LightboxPreviousCommand.Execute(null);
                    e.Handled = true;
                }

                break;
            case Key.Right:
                if (viewModel.LightboxNextCommand.CanExecute(null))
                {
                    viewModel.LightboxNextCommand.Execute(null);
                    e.Handled = true;
                }

                break;
        }
    }

    private void OverviewWebView_OnAdapterCreated(object? sender, EventArgs e)
    {
        if (_subscribedViewModel is not null)
        {
            NavigateOverview(_subscribedViewModel.OverviewHtml);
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

    private void NavigateOverview(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return;
        }

        // A WebView that failed initialization never renders, even though NavigateToString does not throw.
        if (WebViewEnvironmentConfigurator.HasInitializationFailed(OverviewWebView))
        {
            UsePlainFallback(html);
            return;
        }

        try
        {
            OverviewWebView.NavigateToString(html);
            _pendingNavigate = false;
            if (_subscribedViewModel is not null)
            {
                _subscribedViewModel.ShowOverviewPlainFallback = false;
            }
        }
        catch
        {
            _pendingNavigate = true;
            UsePlainFallback(html);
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
