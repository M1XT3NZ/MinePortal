using Avalonia.Controls;
using Avalonia.Platform;

namespace MinePortal.Helpers;

/// <summary>
/// Points WebView2 at a writable AppData folder so installed builds under Program Files
/// do not crash with E_ACCESSDENIED when creating the default user-data folder next to the exe.
/// </summary>
public static class WebViewEnvironmentConfigurator
{
    private static readonly string UserDataFolder = ResolveUserDataFolder();

    public static void Configure(NativeWebView webView)
    {
        ArgumentNullException.ThrowIfNull(webView);
        webView.EnvironmentRequested += OnEnvironmentRequested;
    }

    private static void OnEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs args)
    {
        if (args is WindowsWebView2EnvironmentRequestedEventArgs windowsArgs)
        {
            windowsArgs.UserDataFolder = UserDataFolder;
        }
    }

    private static string ResolveUserDataFolder()
    {
        var folder = Path.Combine(new AppDataPaths().RootDirectory, "cache", "webview2");
        Directory.CreateDirectory(folder);
        return folder;
    }
}
