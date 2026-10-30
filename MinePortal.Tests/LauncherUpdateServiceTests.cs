using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class LauncherUpdateServiceTests
{
    [Theory]
    [InlineData("0.2.0", "0.1.0", true)]
    [InlineData("0.1.0", "0.1.0", false)]
    [InlineData("0.1.1", "0.1.0", true)]
    [InlineData("0.0.9", "0.1.0", false)]
    public void IsNewerVersion_ComparesSemverStyle(string candidate, string current, bool expected)
    {
        Assert.Equal(expected, LauncherUpdateService.IsNewerVersion(candidate, current));
    }
}
