using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class PlayTimeFormatterTests
{
    [Theory]
    [InlineData(0, "")]
    [InlineData(45, "45s")]
    [InlineData(90, "1m 30s")]
    [InlineData(60, "1m")]
    [InlineData(3600, "1h")]
    [InlineData(3660, "1h 1m")]
    [InlineData(360000, "100h")]
    public void Format_ProducesCompactLabels(long seconds, string expected) =>
        Assert.Equal(expected, PlayTimeFormatter.Format(seconds));
}
