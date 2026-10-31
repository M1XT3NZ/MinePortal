using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed partial class JavaDiscoveryService(IAppDataPaths appDataPaths) : IJavaService
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);
    private const int MaxConcurrentProbes = 4;
    private const int MaxBundledCandidates = 24;
    private const int MaxPlatformCandidates = 48;

    private readonly object _cacheGate = new();
    private IReadOnlyList<JavaInstallation>? _cachedInstallations;

    public async Task<IReadOnlyList<JavaInstallation>> FindInstallationsAsync(CancellationToken cancellationToken = default)
    {
        lock (_cacheGate)
        {
            if (_cachedInstallations is not null)
            {
                return _cachedInstallations;
            }
        }

        var candidates = DiscoverCandidatePaths(appDataPaths)
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var installations = new ConcurrentBag<JavaInstallation>();
        using var gate = new SemaphoreSlim(MaxConcurrentProbes, MaxConcurrentProbes);
        var probeTasks = candidates.Select(async candidate =>
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var installation = await ProbeInstallationAsync(candidate, cancellationToken);
                if (installation is not null)
                {
                    installations.Add(installation);
                }
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(probeTasks);

        var recommendedPath = installations
            .OrderByDescending(java => java.MajorVersion >= 21)
            .ThenByDescending(java => java.MajorVersion >= 17)
            .ThenByDescending(java => java.MajorVersion)
            .FirstOrDefault()
            ?.Path;

        var ranked = installations
            .OrderByDescending(java => java.Path == recommendedPath)
            .ThenByDescending(java => java.MajorVersion)
            .ThenBy(java => java.Path)
            .Select(java => java with { IsRecommended = java.Path == recommendedPath })
            .ToList();

        lock (_cacheGate)
        {
            _cachedInstallations = ranked;
        }

        return ranked;
    }

    public void InvalidateDiscoveryCache()
    {
        lock (_cacheGate)
        {
            _cachedInstallations = null;
        }
    }

    private static IEnumerable<string> DiscoverCandidatePaths(IAppDataPaths appDataPaths)
    {
        foreach (var pathCandidate in DiscoverBundledRuntimeCandidates(appDataPaths).Take(MaxBundledCandidates))
        {
            yield return pathCandidate;
        }

        foreach (var pathCandidate in DiscoverJavaHomeCandidates())
        {
            yield return pathCandidate;
        }

        foreach (var pathCandidate in DiscoverPathCandidates())
        {
            yield return pathCandidate;
        }

        foreach (var pathCandidate in DiscoverExtraRoots().Take(MaxPlatformCandidates))
        {
            yield return pathCandidate;
        }

        foreach (var pathCandidate in DiscoverPlatformCandidates().Take(MaxPlatformCandidates))
        {
            yield return pathCandidate;
        }
    }

    private static IEnumerable<string> DiscoverExtraRoots()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            foreach (var root in new[]
                     {
                         Path.Combine(home, ".sdkman", "candidates", "java"),
                         Path.Combine(home, ".jdks"),
                         Path.Combine(home, ".jabba", "jdk"),
                         Path.Combine(home, "scoop", "apps"),
                         Path.Combine(home, ".Chocolatey", "lib")
                     })
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var javaPath in SafeEnumerateFiles(root, GetJavaExecutableName(), maxDepth: 6))
                {
                    yield return javaPath;
                }
            }
        }

        // Chocolatey / Scoop machine-wide shims when present.
        foreach (var shimRoot in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "chocolatey", "bin"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop", "shims")
                 })
        {
            if (string.IsNullOrWhiteSpace(shimRoot))
            {
                continue;
            }

            yield return Path.Combine(shimRoot, GetJavaExecutableName());
        }

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            foreach (var root in new[] { "/usr/lib/jvm", "/usr/local/opt", "/opt/homebrew/opt" })
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var javaPath in SafeEnumerateFiles(root, GetJavaExecutableName(), maxDepth: 5))
                {
                    yield return javaPath;
                }
            }
        }
    }

    private static IEnumerable<string> DiscoverBundledRuntimeCandidates(IAppDataPaths appDataPaths)
    {
        // Only scan known runtime roots — never the whole Minecraft tree (libraries/versions drown discovery).
        foreach (var root in new[]
                 {
                     Path.Combine(appDataPaths.MinecraftDirectory, "runtime"),
                     Path.Combine(appDataPaths.MinecraftDirectory, "runtimes"),
                     Path.Combine(appDataPaths.MinecraftDirectory, "java")
                 })
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var javaPath in SafeEnumerateFiles(root, GetJavaExecutableName(), maxDepth: 5))
            {
                yield return javaPath;
            }
        }
    }

    private static IEnumerable<string> DiscoverJavaHomeCandidates()
    {
        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        if (!string.IsNullOrWhiteSpace(javaHome))
        {
            yield return Path.Combine(javaHome, "bin", GetJavaExecutableName());
        }
    }

    private static IEnumerable<string> DiscoverPathCandidates()
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path))
        {
            yield break;
        }

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return Path.Combine(directory, GetJavaExecutableName());
        }
    }

    private static IEnumerable<string> DiscoverPlatformCandidates()
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (var root in GetWindowsJavaRoots())
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var javaPath in SafeEnumerateFiles(root, GetJavaExecutableName(), 4))
                {
                    yield return javaPath;
                }
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            foreach (var root in new[]
                     {
                         "/Library/Java/JavaVirtualMachines",
                         Path.Combine(
                             Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                             "Library",
                             "Java",
                             "JavaVirtualMachines")
                     })
            {
                if (!Directory.Exists(root))
                {
                    continue;
                }

                foreach (var javaPath in SafeEnumerateFiles(root, GetJavaExecutableName(), 5))
                {
                    yield return javaPath;
                }
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            foreach (var directPath in new[] { "/usr/bin/java", "/usr/local/bin/java" })
            {
                yield return directPath;
            }

            if (Directory.Exists("/usr/lib/jvm"))
            {
                foreach (var javaPath in SafeEnumerateFiles("/usr/lib/jvm", GetJavaExecutableName(), 4))
                {
                    yield return javaPath;
                }
            }
        }
    }

    private static IEnumerable<string> GetWindowsJavaRoots()
    {
        foreach (var specialFolder in new[]
                 {
                     Environment.SpecialFolder.ProgramFiles,
                     Environment.SpecialFolder.ProgramFilesX86
                 })
        {
            var programFiles = Environment.GetFolderPath(specialFolder);
            if (string.IsNullOrWhiteSpace(programFiles))
            {
                continue;
            }

            yield return Path.Combine(programFiles, "Java");
            yield return Path.Combine(programFiles, "Eclipse Adoptium");
            yield return Path.Combine(programFiles, "Microsoft");
            yield return Path.Combine(programFiles, "BellSoft");
            yield return Path.Combine(programFiles, "Amazon Corretto");
            yield return Path.Combine(programFiles, "Zulu");
        }
    }

    private static IEnumerable<string> SafeEnumerateFiles(string root, string fileName, int maxDepth)
    {
        var pending = new Queue<(string Directory, int Depth)>();
        pending.Enqueue((root, 0));

        while (pending.Count > 0)
        {
            var (directory, depth) = pending.Dequeue();

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(directory, fileName);
            }
            catch
            {
                continue;
            }

            foreach (var file in files)
            {
                yield return file;
            }

            if (depth >= maxDepth)
            {
                continue;
            }

            IEnumerable<string> childDirectories;
            try
            {
                childDirectories = Directory.EnumerateDirectories(directory);
            }
            catch
            {
                continue;
            }

            foreach (var childDirectory in childDirectories)
            {
                pending.Enqueue((childDirectory, depth + 1));
            }
        }
    }

    public Task<JavaInstallation?> ProbeInstallationAsync(string javaExecutablePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(javaExecutablePath))
        {
            return Task.FromResult<JavaInstallation?>(null);
        }

        return ProbeAsync(javaExecutablePath.Trim(), cancellationToken);
    }

    private static async Task<JavaInstallation?> ProbeAsync(string javaPath, CancellationToken cancellationToken)
    {
        try
        {
            using var process = new Process();
            process.StartInfo = new ProcessStartInfo
            {
                FileName = javaPath,
                Arguments = "-version",
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var exitTask = process.WaitForExitAsync(cancellationToken);
            var completedTask = await Task.WhenAny(exitTask, Task.Delay(ProbeTimeout, cancellationToken));

            if (completedTask != exitTask)
            {
                TryKill(process);
                return null;
            }

            var output = $"{await outputTask}{Environment.NewLine}{await errorTask}";
            var version = ParseVersion(output);
            if (version is null)
            {
                return null;
            }

            return new JavaInstallation(
                javaPath,
                version.RawVersion,
                version.MajorVersion,
                IsBundled: IsBundledRuntime(javaPath),
                IsRecommended: false);
        }
        catch
        {
            return null;
        }
    }

    public static int ParseMajorVersion(string rawVersion)
    {
        var parts = rawVersion.Split(['.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return 0;
        }

        if (parts[0] == "1" && parts.Length > 1 && int.TryParse(parts[1], out var legacyMajorVersion))
        {
            return legacyMajorVersion;
        }

        return int.TryParse(parts[0], out var majorVersion) ? majorVersion : 0;
    }

    public static JavaInstallation? PreferRecommended(IEnumerable<JavaInstallation> installations)
    {
        var list = installations.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        var recommendedPath = list
            .OrderByDescending(java => java.MajorVersion >= 21)
            .ThenByDescending(java => java.MajorVersion >= 17)
            .ThenByDescending(java => java.MajorVersion)
            .First()
            .Path;

        return list
            .OrderByDescending(java => java.Path == recommendedPath)
            .ThenByDescending(java => java.MajorVersion)
            .ThenBy(java => java.Path)
            .Select(java => java with { IsRecommended = java.Path == recommendedPath })
            .First();
    }

    private static JavaVersionInfo? ParseVersion(string output)
    {
        var match = JavaVersionRegex().Match(output);
        if (!match.Success)
        {
            return null;
        }

        var rawVersion = match.Groups["version"].Value;
        var majorVersion = ParseMajorVersion(rawVersion);
        if (majorVersion <= 0)
        {
            return null;
        }

        return new JavaVersionInfo(rawVersion, majorVersion);
    }

    private static string GetJavaExecutableName()
    {
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "java.exe" : "java";
    }

    private static bool IsBundledRuntime(string javaPath)
    {
        return javaPath.Contains("runtime", StringComparison.OrdinalIgnoreCase)
               || javaPath.Contains("jre", StringComparison.OrdinalIgnoreCase);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    [GeneratedRegex("(?:java|openjdk)\\s+version\\s+\"(?<version>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex JavaVersionRegex();

    private sealed record JavaVersionInfo(string RawVersion, int MajorVersion);
}
