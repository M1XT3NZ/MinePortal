using System.Security.Cryptography;
using System.Text;

namespace MinePortal.Tests.Services.Settings;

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

    [Fact]
    public void ComputeSha256Hex_MatchesKnownDigest()
    {
        var payload = Encoding.UTF8.GetBytes("mineportal-update");
        var expected = Convert.ToHexString(SHA256.HashData(payload));
        Assert.Equal(expected, LauncherUpdateService.ComputeSha256Hex(payload));
    }

    [Fact]
    public void WriteApplyScripts_CreatesPlatformScripts()
    {
        var root = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var package = Path.Combine(root, "MinePortal-9.9.9.zip");
            File.WriteAllText(package, "placeholder");

            var scripts = LauncherUpdateService.WriteApplyScripts(package, "9.9.9");

            Assert.True(File.Exists(scripts.CmdPath));
            Assert.True(File.Exists(scripts.PowerShellPath));
            Assert.True(File.Exists(scripts.ShellPath));

            var cmd = File.ReadAllText(scripts.CmdPath);
            var ps1 = File.ReadAllText(scripts.PowerShellPath);
            var sh = File.ReadAllText(scripts.ShellPath);

            Assert.Contains("tasklist", cmd, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Expand-Archive", ps1, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("#!/usr/bin/env bash", sh);
            Assert.Contains("unzip", sh, StringComparison.Ordinal);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }

    [Fact]
    public void ParseUpdateFeed_ReadsGitHubReleaseAndPicksWindowsZip()
    {
        const string json =
            """
            {
              "tag_name": "v0.2.0",
              "html_url": "https://github.com/M1XT3NZ/MinePortal/releases/tag/v0.2.0",
              "body": "Faster CurseForge syncing.",
              "published_at": "2026-12-20T10:00:00Z",
              "assets": [
                {
                  "name": "MinePortal-0.2.0-win-x64-Setup.exe",
                  "browser_download_url": "https://github.com/M1XT3NZ/MinePortal/releases/download/v0.2.0/MinePortal-0.2.0-win-x64-Setup.exe",
                  "digest": "sha256:1111"
                },
                {
                  "name": "MinePortal-0.2.0-win-x64.zip",
                  "browser_download_url": "https://github.com/M1XT3NZ/MinePortal/releases/download/v0.2.0/MinePortal-0.2.0-win-x64.zip",
                  "digest": "sha256:abcdef0123"
                }
              ]
            }
            """;

        var manifest = LauncherUpdateService.ParseUpdateFeed(json);

        Assert.NotNull(manifest);
        Assert.Equal("0.2.0", manifest.Version);
        Assert.Equal("https://github.com/M1XT3NZ/MinePortal/releases/download/v0.2.0/MinePortal-0.2.0-win-x64.zip", manifest.DownloadUrl);
        Assert.Equal("abcdef0123", manifest.Sha256);
        Assert.Equal("https://github.com/M1XT3NZ/MinePortal/releases/download/v0.2.0/MinePortal-0.2.0-win-x64-Setup.exe", manifest.InstallerUrl);
        Assert.Equal("1111", manifest.InstallerSha256);
        Assert.Equal("Faster CurseForge syncing.", manifest.ReleaseNotes);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero), manifest.PublishedAt);
    }

    [Fact]
    public void ParseUpdateFeed_GitHubReleaseWithoutPackage_FallsBackToReleasePage()
    {
        const string json =
            """
            { "tag_name": "v0.2.0", "html_url": "https://github.com/M1XT3NZ/MinePortal/releases/tag/v0.2.0", "assets": [] }
            """;

        var manifest = LauncherUpdateService.ParseUpdateFeed(json);

        Assert.NotNull(manifest);
        Assert.Equal("https://github.com/M1XT3NZ/MinePortal/releases/tag/v0.2.0", manifest.DownloadUrl);
        Assert.Null(manifest.Sha256);
    }

    [Fact]
    public void ParseUpdateFeed_ReadsLegacyManifest()
    {
        const string json =
            """
            {
              "version": "0.1.1",
              "downloadUrl": "https://github.com/M1XT3NZ/MinePortal/releases/download/v0.1.1/MinePortal-0.1.1-win-x64.zip",
              "releaseNotes": "Legacy feed.",
              "sha256": "28fb"
            }
            """;

        var manifest = LauncherUpdateService.ParseUpdateFeed(json);

        Assert.NotNull(manifest);
        Assert.Equal("0.1.1", manifest.Version);
        Assert.EndsWith("MinePortal-0.1.1-win-x64.zip", manifest.DownloadUrl);
        Assert.Equal("28fb", manifest.Sha256);
        Assert.Equal("Legacy feed.", manifest.ReleaseNotes);
    }

    [Fact]
    public void RequiresInstallerUpdate_TrueForSetupInstallsFalseForWritablePortableFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            Assert.False(LauncherUpdateService.RequiresInstallerUpdate(root));
            Assert.Empty(Directory.EnumerateFileSystemEntries(root));

            File.WriteAllText(Path.Combine(root, "unins000.exe"), "uninstaller");
            Assert.True(LauncherUpdateService.RequiresInstallerUpdate(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void BuildScripts_ContainWaitAndRelaunchSteps()
    {
        Assert.Contains("timeout", LauncherUpdateService.BuildCmdScript(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Get-Process", LauncherUpdateService.BuildPowerShellScript(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("kill -0", LauncherUpdateService.BuildShellScript(), StringComparison.Ordinal);
    }
}
