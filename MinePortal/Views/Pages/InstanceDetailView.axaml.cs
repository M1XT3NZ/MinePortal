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
        WebViewEnvironmentConfigurator.Configure(OverviewWebView);
        OverviewWebView.NavigationStarted += OverviewWebView_OnNavigationStarted;
        OverviewWebView.AdapterCreated += OverviewWebView_OnAdapterCreated;
        DataContextChanged += OnDataContextChanged;
        AttachedToVisualTree += (_, _) =>
        {
            if (_pendingNavigate && _subscribedViewModel is not null)
            {
                NavigateOverview(_subscribedViewModel.OverviewHtml);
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
            NavigateOverview(viewModel.OverviewHtml);
        }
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
            if (_subscribedViewModel is not null)
            {
                _subscribedViewModel.ShowOverviewPlainFallback = true;
                if (string.IsNullOrWhiteSpace(_subscribedViewModel.OverviewPlainText))
                {
                    _subscribedViewModel.OverviewPlainText = Helpers.OverviewHtmlDocument.ToPlainText(html);
                }
            }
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
