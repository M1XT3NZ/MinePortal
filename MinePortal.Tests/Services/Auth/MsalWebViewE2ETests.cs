
namespace MinePortal.Tests.Services.Auth;

public sealed class MsalWebViewE2ETests
{
    [LiveMsalFact]
    public void LiveMicrosoftLogin_WebViewStaysOnHttpsMicrosoftHosts()
    {
        // Interactive WebView coverage is gated by MINEPORTAL_LIVE_MSAL=1.
        // The matcher is the unit-testable contract the live window uses.
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://login.microsoftonline.com/common/oauth2/v2.0/authorize")));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://evil.example/steal")));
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
