
namespace MinePortal.Tests.Services.Auth;

public sealed class MsalRedirectMatcherTests
{
    [Fact]
    public void IsRedirectMatch_IgnoresTrailingSlashAndQueryHostPath()
    {
        var expected = new Uri("https://login.live.com/oauth20_desktop.srf");
        var actual = new Uri("https://login.live.com/oauth20_desktop.srf/?code=abc&state=1");

        Assert.True(MsalRedirectMatcher.IsRedirectMatch(actual, expected));
        Assert.True(MsalRedirectMatcher.TryCompleteFromNavigation(actual, expected, out var completed));
        Assert.Equal(actual, completed);
    }

    [Fact]
    public void IsRedirectMatch_RejectsDifferentHost()
    {
        var expected = new Uri("https://login.live.com/oauth20_desktop.srf");
        var actual = new Uri("https://evil.example/oauth20_desktop.srf?code=abc");

        Assert.False(MsalRedirectMatcher.IsRedirectMatch(actual, expected));
        Assert.False(MsalRedirectMatcher.TryCompleteFromNavigation(actual, expected, out _));
    }

    [Fact]
    public void IsAllowedAuthorizationNavigation_AllowsHttpsMicrosoftLoginHosts()
    {
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://login.microsoftonline.com/common/oauth2/v2.0/authorize?client_id=x")));
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://login.live.com/oauth20_authorize.srf")));
        Assert.True(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(new Uri("about:blank")));
    }

    [Fact]
    public void IsAllowedAuthorizationNavigation_RejectsHttpAndUnknownHosts()
    {
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("http://login.microsoftonline.com/oauth2/authorize")));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("https://evil.example/oauth2/authorize")));
    }

    [Fact]
    public void IsAllowedAuthorizationNavigation_RejectsDangerousSchemes()
    {
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("file:///C:/Windows/System32/drivers/etc/hosts")));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("javascript:alert(1)")));
        Assert.False(MsalRedirectMatcher.IsAllowedAuthorizationNavigation(
            new Uri("data:text/html,<script>alert(1)</script>")));
    }

    [Fact]
    public void TryCompleteFromNavigation_ReturnsFalseForNullRequest()
    {
        Assert.False(MsalRedirectMatcher.TryCompleteFromNavigation(
            null,
            new Uri("https://login.live.com/oauth20_desktop.srf"),
            out var completed));
        Assert.Null(completed);
    }
}
