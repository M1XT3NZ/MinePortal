using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MinePortal.Helpers;

namespace MinePortal.Services.Settings;

public sealed class LauncherUpdateService(
    HttpClient httpClient,
    ILauncherDownloadReporter downloadReporter,
    IAppDataPaths appDataPaths) : ILauncherUpdateService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public event EventHandler? ShutdownRequested;

    public async Task<LauncherUpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var manifestUrl = Constants.DefaultUpdateManifestUrl;

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(HttpRequestTimeouts.UpdateCheck);
            using var request = new HttpRequestMessage(HttpMethod.Get, manifestUrl);
            // The GitHub API rejects requests without a User-Agent and versions its media type.
            if (httpClient.DefaultRequestHeaders.UserAgent.Count == 0)
            {
                request.Headers.UserAgent.ParseAdd($"MinePortal/{Constants.ApplicationVersion}");
            }

            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await httpClient.SendAsync(request, timeout.Token);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound
                && IsGitHubReleasesUrl(manifestUrl))
            {
                return new LauncherUpdateCheckResult(
                    false,
                    Constants.ApplicationVersion,
                    null,
                    null,
                    null,
                    "No published MinePortal release was found on GitHub.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new LauncherUpdateCheckResult(
                    false,
                    Constants.ApplicationVersion,
                    null,
                    null,
                    null,
                    $"Update check failed ({(int)response.StatusCode}). The feed may be unavailable.");
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            var manifest = ParseUpdateFeed(body);
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Version))
            {
                return new LauncherUpdateCheckResult(
                    false,
                    Constants.ApplicationVersion,
                    null,
                    null,
                    null,
                    "Update feed returned an empty manifest.");
            }

            var available = IsNewerVersion(manifest.Version, Constants.ApplicationVersion);
            return new LauncherUpdateCheckResult(
                available,
                Constants.ApplicationVersion,
                manifest.Version.Trim(),
                string.IsNullOrWhiteSpace(manifest.DownloadUrl) ? null : manifest.DownloadUrl.Trim(),
                string.IsNullOrWhiteSpace(manifest.ReleaseNotes) ? null : manifest.ReleaseNotes.Trim(),
                available
                    ? $"MinePortal {manifest.Version} is available (you have {Constants.ApplicationVersion})."
                    : $"MinePortal is up to date ({Constants.ApplicationVersion}).",
                string.IsNullOrWhiteSpace(manifest.Sha256) ? null : manifest.Sha256.Trim(),
                string.IsNullOrWhiteSpace(manifest.InstallerUrl) ? null : manifest.InstallerUrl.Trim(),
                string.IsNullOrWhiteSpace(manifest.InstallerSha256) ? null : manifest.InstallerSha256.Trim());
        }
        catch (Exception exception)
        {
            return new LauncherUpdateCheckResult(
                false,
                Constants.ApplicationVersion,
                null,
                null,
                null,
                $"Could not check for updates: {exception.Message}");
        }
    }

    /// <summary>
    /// Reads either a GitHub release (<c>/repos/{owner}/{repo}/releases/latest</c>) or the
    /// legacy flat manifest (<c>version</c>, <c>downloadUrl</c>, <c>releaseNotes</c>, <c>sha256</c>).
    /// </summary>
    public static LauncherUpdateManifest? ParseUpdateFeed(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!root.TryGetProperty("tag_name", out var tagName) || tagName.ValueKind != JsonValueKind.String)
        {
            return root.Deserialize<LauncherUpdateManifest>(JsonOptions);
        }

        var manifest = new LauncherUpdateManifest
        {
            Version = (tagName.GetString() ?? string.Empty).Trim().TrimStart('v', 'V'),
            ReleaseNotes = GetString(root, "body") ?? string.Empty,
            DownloadUrl = GetString(root, "html_url") ?? string.Empty,
            PublishedAt = root.TryGetProperty("published_at", out var publishedAt)
                          && publishedAt.ValueKind == JsonValueKind.String
                          && publishedAt.TryGetDateTimeOffset(out var published)
                ? published
                : null
        };

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = GetString(asset, "name");
                var downloadUrl = GetString(asset, "browser_download_url");
                if (name is null || downloadUrl is null)
                {
                    continue;
                }

                // GitHub publishes "sha256:<hex>" for every uploaded asset.
                var digest = GetString(asset, "digest");
                var sha256 = digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? digest["sha256:".Length..]
                    : null;

                if (name.EndsWith(Constants.UpdatePackageAssetSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    manifest.DownloadUrl = downloadUrl;
                    manifest.Sha256 = sha256;
                }
                else if (name.EndsWith(Constants.UpdateInstallerAssetSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    manifest.InstallerUrl = downloadUrl;
                    manifest.InstallerSha256 = sha256;
                }
            }
        }

        return manifest;
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // A release's HTML page (used when no package asset is attached) — not a downloadable package.
    private static bool IsReleasePageUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.Contains("/releases/tag/", StringComparison.OrdinalIgnoreCase);

    private static bool IsGitHubReleasesUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.Contains("/releases", StringComparison.OrdinalIgnoreCase);

    public Task OpenDownloadPageAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(result.DownloadUrl))
        {
            throw new InvalidOperationException("No download URL is available for this update.");
        }

        Process.Start(new ProcessStartInfo(result.DownloadUrl) { UseShellExecute = true });
        return Task.CompletedTask;
    }

    public async Task DownloadUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default)
    {
        var installDirectory = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        if (OperatingSystem.IsWindows()
            && RequiresInstallerUpdate(installDirectory)
            && !string.IsNullOrWhiteSpace(result.InstallerUrl)
            && !string.IsNullOrWhiteSpace(result.AvailableVersion))
        {
            await DownloadUpdateFileAsync(
                result.AvailableVersion,
                result.InstallerUrl,
                result.InstallerSha256,
                $"MinePortal-{result.AvailableVersion}-Setup.exe",
                cancellationToken);
            return;
        }

        var destination = await DownloadPackageCoreAsync(result, cancellationToken);
        WriteApplyScripts(destination, result.AvailableVersion!);
    }

    public async Task ApplyUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(result.AvailableVersion))
        {
            throw new InvalidOperationException("No update version is available to apply.");
        }

        var installDirectory = Path.GetDirectoryName(Environment.ProcessPath)
                               ?? AppContext.BaseDirectory;

        // Setup installs into Program Files, which this (non-elevated) process cannot write to, so
        // unpacking the zip over it fails. Installed copies update by running the release's Setup.exe
        // silently instead: it asks for elevation once, replaces the files and relaunches MinePortal.
        if (OperatingSystem.IsWindows() && RequiresInstallerUpdate(installDirectory))
        {
            if (string.IsNullOrWhiteSpace(result.InstallerUrl))
            {
                throw new InvalidOperationException(
                    $"MinePortal {result.AvailableVersion} has no installer attached, and this installation can't be updated in place. Download it from the releases page instead.");
            }

            var setupPath = Path.Combine(
                appDataPaths.RootDirectory,
                "updates",
                $"MinePortal-{result.AvailableVersion}-Setup.exe");
            if (!File.Exists(setupPath)
                || (!string.IsNullOrWhiteSpace(result.InstallerSha256)
                    && !(await ComputeSha256HexAsync(setupPath, cancellationToken))
                        .Equals(result.InstallerSha256.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                setupPath = await DownloadUpdateFileAsync(
                    result.AvailableVersion,
                    result.InstallerUrl,
                    result.InstallerSha256,
                    $"MinePortal-{result.AvailableVersion}-Setup.exe",
                    cancellationToken);
            }

            Process.Start(new ProcessStartInfo(setupPath)
            {
                // Shell execute so Windows shows the UAC prompt Setup's manifest asks for.
                UseShellExecute = true,
                Arguments = "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS"
            });
            ShutdownRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        var packagePath = ResolveExistingPackagePath(result.AvailableVersion)
                          ?? await DownloadPackageCoreAsync(result, cancellationToken);

        var scripts = WriteApplyScripts(packagePath, result.AvailableVersion);
        var pid = Environment.ProcessId;
        var relaunchPath = Environment.ProcessPath ?? Path.Combine(installDirectory, "MinePortal");

        StartDetachedApply(scripts, packagePath, installDirectory, relaunchPath, pid);
        ShutdownRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// True when the app was installed by Setup (its uninstaller sits next to the exe) or its folder
    /// is not writable, i.e. the zip cannot be unpacked over it.
    /// </summary>
    public static bool RequiresInstallerUpdate(string installDirectory)
    {
        if (File.Exists(Path.Combine(installDirectory, "unins000.exe")))
        {
            return true;
        }

        try
        {
            var probe = Path.Combine(installDirectory, $".mineportal-write-test-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return false;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    public string? ResolveExistingPackagePath(string version)
    {
        var updatesDirectory = Path.Combine(appDataPaths.RootDirectory, "updates");
        if (!Directory.Exists(updatesDirectory))
        {
            return null;
        }

        foreach (var extension in new[] { ".zip", ".exe", ".msi", string.Empty })
        {
            var candidate = Path.Combine(updatesDirectory, $"MinePortal-{version}{extension}");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Directory.EnumerateFiles(updatesDirectory, $"MinePortal-{version}*")
            .FirstOrDefault(path => !path.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
                                    && !path.Contains("apply-", StringComparison.OrdinalIgnoreCase));
    }

    private Task<string> DownloadPackageCoreAsync(
        LauncherUpdateCheckResult result,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(result.DownloadUrl) || string.IsNullOrWhiteSpace(result.AvailableVersion))
        {
            throw new InvalidOperationException("No downloadable update is available.");
        }

        if (IsReleasePageUrl(result.DownloadUrl))
        {
            throw new InvalidOperationException(
                $"MinePortal {result.AvailableVersion} has no Windows update package attached. Open the download page instead.");
        }

        var extension = Path.GetExtension(new Uri(result.DownloadUrl).AbsolutePath);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".zip";
        }

        return DownloadUpdateFileAsync(
            result.AvailableVersion,
            result.DownloadUrl,
            result.Sha256,
            $"MinePortal-{result.AvailableVersion}{extension}",
            cancellationToken);
    }

    private async Task<string> DownloadUpdateFileAsync(
        string version,
        string url,
        string? sha256,
        string fileName,
        CancellationToken cancellationToken)
    {
        var operation = downloadReporter.StartOperation(
            $"Update MinePortal {version}",
            "Downloading launcher update.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;
        string? partialPath = null;

        try
        {
            var updatesDirectory = Path.Combine(appDataPaths.RootDirectory, "updates");
            Directory.CreateDirectory(updatesDirectory);
            var destination = Path.Combine(updatesDirectory, fileName);

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            partialPath = $"{destination}.part";
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
            {
                var buffer = new byte[128 * 1024];
                long progressed = 0;
                var total = response.Content.Headers.ContentLength ?? 0;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    progressed += read;
                    if (total > 0)
                    {
                        downloadReporter.ReportByteProgress(operationId, progressed, total);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(sha256))
            {
                var actualHash = await ComputeSha256HexAsync(partialPath, cancellationToken);
                if (!actualHash.Equals(sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "Downloaded update failed SHA-256 verification. The file was discarded.");
                }
            }

            File.Move(partialPath, destination, overwrite: true);
            partialPath = null;
            downloadReporter.CompleteOperation(
                operationId,
                $"Update downloaded to {destination}.");
            return destination;
        }
        catch (OperationCanceledException)
        {
            TryDeletePartial(partialPath);
            downloadReporter.CancelOperation(operationId, "Launcher update download cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            TryDeletePartial(partialPath);
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public static ApplyScriptPaths WriteApplyScripts(string packagePath, string version)
    {
        var directory = Path.GetDirectoryName(packagePath)!;
        var cmdPath = Path.Combine(directory, $"apply-{version}.cmd");
        var ps1Path = Path.Combine(directory, $"apply-{version}.ps1");
        var shPath = Path.Combine(directory, $"apply-{version}.sh");

        // Placeholder install/relaunch filled at apply time via args, but scripts also document manual use.
        File.WriteAllText(cmdPath, BuildCmdScript(), Encoding.ASCII);
        File.WriteAllText(ps1Path, BuildPowerShellScript(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(shPath, BuildShellScript(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        return new ApplyScriptPaths(cmdPath, ps1Path, shPath);
    }

    public static string BuildCmdScript() =>
        """
        @echo off
        setlocal
        set "PACKAGE=%~1"
        set "INSTALL=%~2"
        set "RELAUNCH=%~3"
        set "PID=%~4"
        if "%PACKAGE%"=="" exit /b 1
        :wait
        tasklist /FI "PID eq %PID%" 2>NUL | find "%PID%" >NUL
        if %ERRORLEVEL%==0 (
          timeout /t 1 /nobreak >NUL
          goto wait
        )
        if /I "%PACKAGE:~-4%"==".zip" (
          powershell -NoProfile -ExecutionPolicy Bypass -Command "Expand-Archive -LiteralPath '%PACKAGE%' -DestinationPath '%INSTALL%' -Force"
        ) else (
          copy /Y "%PACKAGE%" "%INSTALL%\"
        )
        start "" "%RELAUNCH%"
        endlocal
        """;

    public static string BuildPowerShellScript() =>
        """
        param(
          [Parameter(Mandatory=$true)][string]$Package,
          [Parameter(Mandatory=$true)][string]$InstallDir,
          [Parameter(Mandatory=$true)][string]$Relaunch,
          [Parameter(Mandatory=$true)][int]$ProcessId
        )
        $log = [IO.Path]::ChangeExtension($PSCommandPath, '.log')
        Start-Transcript -LiteralPath $log -Force | Out-Null
        try {
          while (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue) {
            Start-Sleep -Seconds 1
          }
          if ($Package.ToLowerInvariant().EndsWith('.zip')) {
            Expand-Archive -LiteralPath $Package -DestinationPath $InstallDir -Force -ErrorAction Stop
          } else {
            Copy-Item -LiteralPath $Package -Destination $InstallDir -Force -ErrorAction Stop
          }
        } catch {
          Write-Output "Update failed: $_"
        } finally {
          # Relaunch whatever is installed now, so a failed update never leaves the user with no launcher.
          Start-Process -FilePath $Relaunch
          Stop-Transcript | Out-Null
        }
        """;

    public static string BuildShellScript() =>
        """
        #!/usr/bin/env bash
        set -euo pipefail
        PACKAGE="${1:?}"
        INSTALL="${2:?}"
        RELAUNCH="${3:?}"
        PID="${4:?}"
        while kill -0 "$PID" 2>/dev/null; do sleep 1; done
        if [[ "$PACKAGE" == *.zip ]]; then
          unzip -o "$PACKAGE" -d "$INSTALL"
        else
          cp -f "$PACKAGE" "$INSTALL/"
        fi
        nohup "$RELAUNCH" >/dev/null 2>&1 &
        """;

    private static void StartDetachedApply(
        ApplyScriptPaths scripts,
        string packagePath,
        string installDirectory,
        string relaunchPath,
        int pid)
    {
        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell",
                Arguments =
                    $"-NoProfile -ExecutionPolicy Bypass -File \"{scripts.PowerShellPath}\" -Package \"{packagePath}\" -InstallDir \"{installDirectory}\" -Relaunch \"{relaunchPath}\" -ProcessId {pid}",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/chmod",
                Arguments = $"+x \"{scripts.ShellPath}\"",
                UseShellExecute = false
            })?.WaitForExit(3000);
        }
        catch
        {
            // Best-effort chmod.
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = scripts.ShellPath,
            Arguments = $"\"{packagePath}\" \"{installDirectory}\" \"{relaunchPath}\" {pid}",
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }

    private static async Task<string> ComputeSha256HexAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    public static string ComputeSha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    private static void TryDeletePartial(string? partialPath)
    {
        if (string.IsNullOrWhiteSpace(partialPath) || !File.Exists(partialPath))
        {
            return;
        }

        try
        {
            File.Delete(partialPath);
        }
        catch
        {
            // Best-effort cleanup of incomplete downloads.
        }
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        if (!Version.TryParse(Normalize(candidate), out var candidateVersion))
        {
            return !string.Equals(candidate.Trim(), current.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        if (!Version.TryParse(Normalize(current), out var currentVersion))
        {
            return true;
        }

        return candidateVersion > currentVersion;
    }

    private static string Normalize(string version)
    {
        var trimmed = version.Trim().TrimStart('v', 'V');
        var parts = trimmed.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        while (parts.Length < 3)
        {
            trimmed += ".0";
            parts = trimmed.Split('.');
        }

        return string.Join('.', parts.Take(4));
    }
}

public sealed record ApplyScriptPaths(string CmdPath, string PowerShellPath, string ShellPath);
