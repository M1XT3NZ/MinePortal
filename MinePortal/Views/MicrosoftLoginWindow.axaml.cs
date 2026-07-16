using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MinePortal.Views;

public partial class MicrosoftLoginWindow : Window
{
    private readonly TaskCompletionSource<Uri> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenRegistration _cancellationRegistration;
    private Uri? _redirectUri;

    public MicrosoftLoginWindow()
    {
        InitializeComponent();
    }

    public async Task<Uri> AuthenticateAsync(
        Window? owner,
        Uri authorizationUri,
        Uri redirectUri,
        CancellationToken cancellationToken)
    {
        _redirectUri = redirectUri;
        LoginWebView.NavigationStarted += LoginWebView_OnNavigationStarted;
        Closing += MicrosoftLoginWindow_OnClosing;

        _cancellationRegistration = cancellationToken.Register(() =>
        {
            _completion.TrySetCanceled(cancellationToken);
            Avalonia.Threading.Dispatcher.UIThread.Post(Close);
        });

        if (owner is null)
        {
            Show();
        }
        else
        {
            _ = ShowDialog(owner);
        }

        LoginWebView.Navigate(authorizationUri);

        try
        {
            return await _completion.Task;
        }
        finally
        {
            _cancellationRegistration.Dispose();
            LoginWebView.NavigationStarted -= LoginWebView_OnNavigationStarted;
            Closing -= MicrosoftLoginWindow_OnClosing;
            Close();
        }
    }

    private void LoginWebView_OnNavigationStarted(object? sender, WebViewNavigationStartingEventArgs args)
    {
        if (_redirectUri is null || args.Request is null || !IsRedirectMatch(args.Request, _redirectUri))
        {
            return;
        }

        args.Cancel = true;
        _completion.TrySetResult(args.Request);
    }

    private void MicrosoftLoginWindow_OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (!_completion.Task.IsCompleted)
        {
            _completion.TrySetCanceled();
        }
    }

    private void CancelButton_OnClick(object? sender, RoutedEventArgs args)
    {
        _completion.TrySetCanceled();
        Close();
    }

    private static bool IsRedirectMatch(Uri actualUri, Uri expectedRedirectUri)
    {
        return string.Equals(actualUri.Scheme, expectedRedirectUri.Scheme, StringComparison.OrdinalIgnoreCase)
               && string.Equals(actualUri.Host, expectedRedirectUri.Host, StringComparison.OrdinalIgnoreCase)
               && actualUri.Port == expectedRedirectUri.Port
               && string.Equals(
                   actualUri.AbsolutePath.TrimEnd('/'),
                   expectedRedirectUri.AbsolutePath.TrimEnd('/'),
                   StringComparison.OrdinalIgnoreCase);
    }
}
