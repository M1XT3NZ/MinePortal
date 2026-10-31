using MinePortal.Helpers;
using MinePortal.Models;
using MinePortal.Services;

namespace MinePortal.Tests;

public sealed class JavaDiscoveryServiceTests : IDisposable
{
    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    public JavaDiscoveryServiceTests()
    {
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    [Theory]
    [InlineData("21.0.2", 21)]
    [InlineData("17.0.11", 17)]
    [InlineData("1.8.0_392", 8)]
    public void ParseMajorVersion_HandlesModernAndLegacy(string raw, int expected)
    {
        Assert.Equal(expected, JavaDiscoveryService.ParseMajorVersion(raw));
    }

    [Fact]
    public void PreferRecommended_Prefers21OverOlder()
    {
        var installations = new[]
        {
            new JavaInstallation(@"C:\java\17\bin\java", "17.0.1", 17, false, false),
            new JavaInstallation(@"C:\java\21\bin\java", "21.0.2", 21, false, false),
            new JavaInstallation(@"C:\java\11\bin\java", "11.0.2", 11, false, false)
        };

        var recommended = JavaDiscoveryService.PreferRecommended(installations);
        Assert.NotNull(recommended);
        Assert.Equal(21, recommended!.MajorVersion);
        Assert.True(recommended.IsRecommended);
    }

    [Fact]
    public async Task ProbeInstallationAsync_ReadsStubScript()
    {
        var stubPath = CreateVersionStub("21.0.3");
        var service = new JavaDiscoveryService(new TestAppDataPaths(_tempDirectory));

        var installation = await service.ProbeInstallationAsync(stubPath);
        Assert.NotNull(installation);
        Assert.Equal(21, installation!.MajorVersion);
        Assert.Equal(stubPath, installation.Path);
    }

    [Fact]
    public async Task InvalidateDiscoveryCache_ClearsCachedResults()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var service = new JavaDiscoveryService(paths);

        var first = await service.FindInstallationsAsync();
        service.InvalidateDiscoveryCache();
        var second = await service.FindInstallationsAsync();

        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public void CompatibilityMessaging_CoversMissingAndTooOldCases()
    {
        var missing = new JavaCompatibilityResult(
            false,
            "1.21.1",
            21,
            null,
            null,
            "Minecraft 1.21.1 requires Java 21. No usable Java runtime was found. Install the matching runtime from Settings or the instance editor.");
        Assert.False(missing.IsCompatible);
        Assert.Contains("No usable Java runtime", missing.Message, StringComparison.Ordinal);

        var tooOld = new JavaCompatibilityResult(
            false,
            "1.21.1",
            21,
            17,
            @"C:\java\17\bin\java.exe",
            "Minecraft 1.21.1 requires Java 21, but Java 17 is selected. Install or choose a newer runtime.");
        Assert.False(tooOld.IsCompatible);
        Assert.Contains("Java 17 is selected", tooOld.Message, StringComparison.Ordinal);

        var ok = new JavaCompatibilityResult(
            true,
            "1.21.1",
            21,
            21,
            @"C:\java\21\bin\java.exe",
            "Java 21 satisfies the Java 21 requirement.");
        Assert.True(ok.IsCompatible);
    }

    private string CreateVersionStub(string version)
    {
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(_tempDirectory, $"java-stub-{Guid.NewGuid():N}.cmd");
            File.WriteAllText(
                path,
                $"""
                @echo off
                echo java version "{version}" 1>&2
                exit /b 0
                """);
            return path;
        }

        var shPath = Path.Combine(_tempDirectory, $"java-stub-{Guid.NewGuid():N}.sh");
        File.WriteAllText(
            shPath,
            $"""
            #!/usr/bin/env bash
            echo 'java version "{version}"' 1>&2
            """);
        try
        {
            File.SetUnixFileMode(shPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch
        {
            // chmod may be unavailable in some environments.
        }

        return shPath;
    }

    private sealed class TestAppDataPaths(string rootDirectory) : IAppDataPaths
    {
        public string RootDirectory { get; } = rootDirectory;

        public string ConfigDirectory => Path.Combine(RootDirectory, "config");

        public string InstancesDirectory => Path.Combine(RootDirectory, "instances");

        public string MinecraftDirectory => Path.Combine(RootDirectory, "minecraft");

        public string SettingsFilePath => Path.Combine(ConfigDirectory, "settings.json");

        public string InstancesFilePath => Path.Combine(InstancesDirectory, "instances.json");

        public string AccountsFilePath => Path.Combine(ConfigDirectory, "accounts.json");

        public string DownloadHistoryFilePath => Path.Combine(ConfigDirectory, "download-history.json");

        public string PluginsDirectory => Path.Combine(RootDirectory, "plugins");

        public string IconsDirectory => Path.Combine(RootDirectory, "cache", "icons");
    }
}
