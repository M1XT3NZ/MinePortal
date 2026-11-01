using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class LaunchLogPathTests : IDisposable
{
    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData(null, "instance")]
    [InlineData("", "instance")]
    [InlineData("   ", "instance")]
    [InlineData(".", "instance")]
    [InlineData("..", "instance")]
    [InlineData("Normal Pack", "Normal Pack")]
    public void SanitizeFileName_HandlesEmptyAndDotNames(string? input, string expected)
    {
        Assert.Equal(expected, LaunchLogPath.SanitizeFileName(input));
    }

    [Fact]
    public void SanitizeFileName_ReplacesInvalidFilenameCharacters()
    {
        var sanitized = LaunchLogPath.SanitizeFileName(@"Pack:Name/With\Bad*?Chars");
        Assert.True(sanitized.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
        Assert.DoesNotContain('/', sanitized);
        Assert.DoesNotContain('\\', sanitized);
        Assert.Contains("Pack", sanitized, StringComparison.Ordinal);
        Assert.Contains("Chars", sanitized, StringComparison.Ordinal);
    }

    [Fact]
    public void SanitizeFileName_TrimsTrailingDotsAndSpaces()
    {
        Assert.Equal("Pack", LaunchLogPath.SanitizeFileName("Pack...   "));
    }

    [Fact]
    public void SanitizeFileName_TruncatesVeryLongNames()
    {
        var sanitized = LaunchLogPath.SanitizeFileName(new string('a', 200));
        Assert.Equal(80, sanitized.Length);
        Assert.Equal(new string('a', 80), sanitized);
    }

    [Fact]
    public void Create_WritesSanitizedNameUnderLogs()
    {
        var stamp = new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero);
        var path = LaunchLogPath.Create(@"Evil:Pack/Name", _tempDirectory, stamp);

        var expectedName = $"mineportal-launch-20261031-120000-{LaunchLogPath.SanitizeFileName(@"Evil:Pack/Name")}.log";
        Assert.Equal(Path.Combine(_tempDirectory, "logs", expectedName), path);
        Assert.True(Directory.Exists(Path.Combine(_tempDirectory, "logs")));
        Assert.True(Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
