using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Identity.Client.Extensibility;
using MinePortal.Views;

namespace MinePortal.Services;

public sealed class MinePortalMsalWebUi : ICustomWebUi
{
    public async Task<Uri> AcquireAuthorizationCodeAsync(
        Uri authorizationUri,
        Uri redirectUri,
        CancellationToken cancellationToken)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            return await ShowLoginWindowAsync(authorizationUri, redirectUri, cancellationToken);
        }

        var operation = Dispatcher.UIThread.InvokeAsync(
            () => ShowLoginWindowAsync(authorizationUri, redirectUri, cancellationToken));

        return await operation;
    }

    private static Task<Uri> ShowLoginWindowAsync(
        Uri authorizationUri,
        Uri redirectUri,
        CancellationToken cancellationToken)
    {
        var owner = GetMainWindow();
        var window = new MicrosoftLoginWindow();
        return window.AuthenticateAsync(owner, authorizationUri, redirectUri, cancellationToken);
    }

    private static Window? GetMainWindow()
    {
        return Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;
    }
}
