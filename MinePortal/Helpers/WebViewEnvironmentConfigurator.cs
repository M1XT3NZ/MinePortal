using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace MinePortal.Helpers;

/// <summary>
/// Points WebView2 at a writable AppData folder so installed builds under Program Files
/// do not crash with E_ACCESSDENIED when creating the default user-data folder next to the exe.
/// </summary>
public static class WebViewEnvironmentConfigurator
{
    private const int EAccessDenied = unchecked((int)0x80070005);
    private const int MaxExceptionDepth = 8;

    private static readonly string UserDataFolder = ResolveUserDataFolder();

    // Weak keys: a WebView (and the owner captured by its callback) is collectable even if
    // the owner never raised Closed/Detached, so nothing has to unsubscribe.
    private static readonly ConditionalWeakTable<NativeWebView, Registration> Registrations = new();

    private static int _dispatcherHooked;

    public static string ResolvedUserDataFolder => UserDataFolder;

    /// <summary>
    /// Configures <paramref name="webView"/> to use the AppData user-data folder.
    /// <paramref name="onInitializationFailed"/> runs on the UI thread if this WebView's
    /// environment creation fails with access denied (WebViews that already created an
    /// adapter are not affected).
    /// </summary>
    public static void Configure(NativeWebView webView, Action? onInitializationFailed = null)
    {
        ArgumentNullException.ThrowIfNull(webView);
        EnsureDispatcherGuard();

        if (Registrations.TryGetValue(webView, out var existing))
        {
            existing.OnFailed = onInitializationFailed;
            return;
        }

        Registrations.Add(webView, new Registration { OnFailed = onInitializationFailed });
        webView.EnvironmentRequested += OnEnvironmentRequested;
        webView.AdapterCreated += OnAdapterCreated;
    }

    /// <summary>True once <paramref name="webView"/> has failed initialization; it will never render.</summary>
    public static bool HasInitializationFailed(NativeWebView webView) =>
        Registrations.TryGetValue(webView, out var registration) && registration.Failed;

    public static void EnsureDispatcherGuard()
    {
        if (Interlocked.Exchange(ref _dispatcherHooked, 1) == 1)
        {
            return;
        }

        Dispatcher.UIThread.UnhandledException += OnUnhandledException;
    }

    private static void OnEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs args)
    {
        if (args is WindowsWebView2EnvironmentRequestedEventArgs windowsArgs)
        {
            windowsArgs.UserDataFolder = UserDataFolder;
        }
    }

    private static void OnAdapterCreated(object? sender, EventArgs e)
    {
        if (sender is NativeWebView webView && Registrations.TryGetValue(webView, out var registration))
        {
            registration.AdapterReady = true;
        }
    }

    private static void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs args)
    {
        if (!IsWebViewAccessDenied(args.Exception))
        {
            return;
        }

        args.Handled = true;

        // Only WebViews still waiting for an adapter can be the one that failed.
        var pending = new List<Registration>();
        foreach (var (_, registration) in Registrations)
        {
            if (!registration.AdapterReady && !registration.Failed)
            {
                pending.Add(registration);
            }
        }

        foreach (var registration in pending)
        {
            registration.Failed = true;
            try
            {
                registration.OnFailed?.Invoke();
            }
            catch
            {
                // Subscribers must not throw back into the dispatcher guard.
            }
        }
    }

    internal static bool IsWebViewAccessDenied(Exception exception) => IsWebViewAccessDenied(exception, 0);

    private static bool IsWebViewAccessDenied(Exception? exception, int depth)
    {
        if (exception is null || depth > MaxExceptionDepth)
        {
            return false;
        }

        if ((exception is UnauthorizedAccessException || exception.HResult == EAccessDenied)
            && HasWebViewFrame(exception.StackTrace))
        {
            return true;
        }

        if (exception is AggregateException aggregate)
        {
            foreach (var inner in aggregate.InnerExceptions)
            {
                if (IsWebViewAccessDenied(inner, depth + 1))
                {
                    return true;
                }
            }

            return false;
        }

        return IsWebViewAccessDenied(exception.InnerException, depth + 1);
    }

    private static bool HasWebViewFrame(string? stack) =>
        stack is not null
        && (stack.Contains("WebView2", StringComparison.Ordinal)
            || stack.Contains("NativeWebView", StringComparison.Ordinal)
            || stack.Contains("WebViewAdapter", StringComparison.Ordinal));

    private static string ResolveUserDataFolder()
    {
        var folder = Path.Combine(new AppDataPaths().RootDirectory, "cache", "webview2");
        Directory.CreateDirectory(folder);
        return folder;
    }

    private sealed class Registration
    {
        public Action? OnFailed { get; set; }

        public bool AdapterReady { get; set; }

        public bool Failed { get; set; }
    }
}
