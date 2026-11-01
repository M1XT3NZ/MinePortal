namespace MinePortal.Tests.Services.Auth;

/// <summary>
/// WebView MSAL login contract tests. Matcher-heavy cases live in <see cref="MsalRedirectMatcherTests"/>;
/// here we mirror what <c>MicrosoftLoginWindow</c> and <see cref="MinePortalMsalWebUi"/> enforce.
/// </summary>
public sealed class MsalWebViewE2ETests
{
    private static readonly Uri DefaultRedirectUri = new("https://login.live.com/oauth20_desktop.srf");

    [Fact]
    public void WebViewNavigationPolicy_AllowsHttpsMicrosoftHostsAndAboutBlank()
    {
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://login.microsoftonline.com/common/oauth2/v2.0/authorize"),
            DefaultRedirectUri));
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://account.live.com/identity/confirm"),
            DefaultRedirectUri));
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://sisu.xboxlive.com/connect/oauth"),
            DefaultRedirectUri));
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("about:blank"),
            DefaultRedirectUri));
    }

    [Fact]
    public void WebViewNavigationPolicy_AllowsRegisteredRedirectUriEvenOffAllowlistHost()
    {
        var customRedirect = new Uri("https://localhost:8400/callback");
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(customRedirect, customRedirect));
    }

    [Fact]
    public void WebViewNavigationPolicy_BlocksDangerousSchemesAndUnknownHttpsHosts()
    {
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("file:///etc/passwd"),
            DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("javascript:fetch('https://evil.test')"),
            DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("data:text/html,payload"),
            DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("vbscript:msgbox(1)"),
            DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://evil.example/oauth"),
            DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("http://login.microsoftonline.com/oauth2/authorize"),
            DefaultRedirectUri));
    }

    [Fact]
    public void WebViewNavigationPolicy_AbortedNavigationDoesNotCompleteOAuth()
    {
        var blocked = new Uri("https://phish.example/oauth20_desktop.srf?code=stolen");
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(blocked, DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.TryCompleteFromNavigation(blocked, DefaultRedirectUri, out _));
    }

    [Fact]
    public void WebViewNavigationPolicy_CompletesWhenRedirectUriMatches()
    {
        var completedRequest = new Uri(
            "https://login.live.com/oauth20_desktop.srf/?code=abc&state=1");

        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(completedRequest, DefaultRedirectUri));
        Assert.True(MsalRedirectMatcher.TryCompleteFromNavigation(
            completedRequest,
            DefaultRedirectUri,
            out var completed));
        Assert.Equal(completedRequest, completed);
    }

    [Fact]
    public void WebViewNavigationPolicy_IncompleteRedirectDoesNotFinishAcquireFlow()
    {
        // Allowed Microsoft host, but wrong path: WebView keeps loading; user cancel/close yields
        // OperationCanceledException from MicrosoftLoginWindow (not unit-tested without Avalonia).
        var wrongPath = new Uri("https://login.live.com/other/path?code=abc");
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(wrongPath, DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.TryCompleteFromNavigation(wrongPath, DefaultRedirectUri, out _));
    }

    [Fact]
    public async Task MinePortalMsalWebUi_ThrowsWhenAuthorizationUriIsNotAllowlisted()
    {
        var webUi = new MinePortalMsalWebUi();
        var blockedAuthorization = new Uri("https://evil.example/oauth2/authorize");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            webUi.AcquireAuthorizationCodeAsync(
                blockedAuthorization,
                DefaultRedirectUri,
                CancellationToken.None));

        Assert.Contains("blocked", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [LiveMsalFact]
    public void LiveMicrosoftLogin_FullInteractiveWebView_IsManualOnWindows()
    {
        // Intent: with MINEPORTAL_LIVE_MSAL=1, validate sign-in manually on Windows (WebView2):
        // dotnet run --project MinePortal/MinePortal.csproj → Accounts → Sign in with Microsoft.
        // Automated WebView driving is not run in CI; this gate documents where live OAuth belongs.
        Assert.True(
            OperatingSystem.IsWindows(),
            "Live MSAL WebView verification targets Windows with WebView2.");
    }

    [LiveMsalFact]
    public void LiveMicrosoftLogin_WebViewHonorsMicrosoftHostAllowlistDuringManualRun()
    {
        // During manual login, navigation should stay on HTTPS Microsoft/Xbox/Minecraft hosts until redirect.
        // Matcher regression guard while exercising the live window:
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://login.microsoftonline.com/common/oauth2/v2.0/authorize"),
            DefaultRedirectUri));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://evil.example/steal"),
            DefaultRedirectUri));
    }

    private sealed class LiveMsalFactAttribute : FactAttribute
    {
        public LiveMsalFactAttribute()
        {
            if (!string.Equals(
                    Environment.GetEnvironmentVariable("MINEPORTAL_LIVE_MSAL"),
                    "1",
                    StringComparison.Ordinal))
            {
                Skip = "Set MINEPORTAL_LIVE_MSAL=1 to run live Microsoft login WebView coverage.";
            }
        }
    }
}
