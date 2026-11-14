using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class WebViewEnvironmentConfiguratorTests
{
    [Fact]
    public void IsWebViewAccessDenied_TrueForWebView2UnauthorizedAccess()
    {
        var exception = CreateExceptionWithStack(
            new UnauthorizedAccessException("Access is denied. (0x80070005 (E_ACCESSDENIED))"),
            "at Avalonia.Controls.Win.WebView2.WebView2HwndAdapter.CreateBuilder");

        Assert.True(WebViewEnvironmentConfigurator.IsWebViewAccessDenied(exception));
    }

    [Fact]
    public void IsWebViewAccessDenied_FalseForUnrelatedUnauthorizedAccess()
    {
        var exception = CreateExceptionWithStack(
            new UnauthorizedAccessException("Access is denied."),
            "at System.IO.FileStream.ValidateFileHandle");

        Assert.False(WebViewEnvironmentConfigurator.IsWebViewAccessDenied(exception));
    }

    [Fact]
    public void IsWebViewAccessDenied_TrueWhenWrappedInAggregateException()
    {
        var inner = CreateExceptionWithStack(
            new UnauthorizedAccessException("Access is denied."),
            "at Avalonia.Controls.Win.WebView2.WebView2HwndAdapter.CreateBuilder");

        Assert.True(WebViewEnvironmentConfigurator.IsWebViewAccessDenied(new AggregateException(inner)));
    }

    [Fact]
    public void IsWebViewAccessDenied_TrueWhenWrappedInTargetInvocationException()
    {
        var inner = CreateExceptionWithStack(
            new UnauthorizedAccessException("Access is denied."),
            "at Avalonia.Controls.NativeWebView.OnAttachedToVisualTree");

        Assert.True(WebViewEnvironmentConfigurator.IsWebViewAccessDenied(
            new System.Reflection.TargetInvocationException(inner)));
    }

    [Fact]
    public void IsWebViewAccessDenied_TrueForAccessDeniedHResultWithWebViewFrame()
    {
        var exception = CreateExceptionWithStack(
            new System.Runtime.InteropServices.COMException("Access is denied.", unchecked((int)0x80070005)),
            "at Avalonia.Controls.Win.WebView2.WebView2HwndAdapter.CreateBuilder");

        Assert.True(WebViewEnvironmentConfigurator.IsWebViewAccessDenied(exception));
    }

    [Fact]
    public void IsWebViewAccessDenied_FalseForWrappedUnrelatedAccessDenied()
    {
        var inner = CreateExceptionWithStack(
            new UnauthorizedAccessException("Access is denied."),
            "at System.IO.FileStream.ValidateFileHandle");

        Assert.False(WebViewEnvironmentConfigurator.IsWebViewAccessDenied(new AggregateException(inner)));
    }

    [Fact]
    public void ResolvedUserDataFolder_IsUnderMinePortalAppDataCache()
    {
        var folder = WebViewEnvironmentConfigurator.ResolvedUserDataFolder;
        Assert.Contains("MinePortal", folder, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(Path.Combine("cache", "webview2"), folder, StringComparison.OrdinalIgnoreCase);
        Assert.True(Directory.Exists(folder));
    }

    private static Exception CreateExceptionWithStack(Exception exception, string stackFrame)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            typeof(Exception)
                .GetField("_stackTraceString", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(caught, stackFrame + Environment.NewLine);
            return caught;
        }
    }
}
