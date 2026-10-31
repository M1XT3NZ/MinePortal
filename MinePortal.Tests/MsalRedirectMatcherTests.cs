using MinePortal.Services;

namespace MinePortal.Tests;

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
    public void TryCompleteFromNavigation_ReturnsFalseForNullRequest()
    {
        Assert.False(MsalRedirectMatcher.TryCompleteFromNavigation(
            null,
            new Uri("https://login.live.com/oauth20_desktop.srf"),
            out var completed));
        Assert.Null(completed);
    }
}
