using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class OverviewHtmlDocumentTests
{
    [Fact]
    public void Wrap_IncludesImageFitCss()
    {
        var html = OverviewHtmlDocument.Wrap("<p>Hello <img src=\"banner.png\" /></p>", "Pack");

        Assert.Contains(OverviewHtmlDocument.ImageFitCssRule, html, StringComparison.Ordinal);
        Assert.Contains("max-width: 100%", html, StringComparison.Ordinal);
        Assert.Contains("<img src=\"banner.png\" />", html, StringComparison.Ordinal);
        Assert.Contains("Pack", html, StringComparison.Ordinal);
    }
}
