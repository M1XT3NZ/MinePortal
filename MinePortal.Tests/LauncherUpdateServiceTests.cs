using System.Security.Cryptography;
using System.Text;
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
    public void BuildScripts_ContainWaitAndRelaunchSteps()
    {
        Assert.Contains("timeout", LauncherUpdateService.BuildCmdScript(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Get-Process", LauncherUpdateService.BuildPowerShellScript(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("kill -0", LauncherUpdateService.BuildShellScript(), StringComparison.Ordinal);
    }
}
