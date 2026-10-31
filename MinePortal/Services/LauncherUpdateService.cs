using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class LauncherUpdateService(
    HttpClient httpClient,
    ISettingsService settingsService,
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
        var settings = await settingsService.LoadAsync(cancellationToken);
        var manifestUrl = string.IsNullOrWhiteSpace(settings.UpdateManifestUrl)
            ? Constants.DefaultUpdateManifestUrl
            : settings.UpdateManifestUrl.Trim();

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, manifestUrl);
            using var response = await httpClient.SendAsync(request, cancellationToken);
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

            var manifest = await response.Content.ReadFromJsonAsync<LauncherUpdateManifest>(JsonOptions, cancellationToken);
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
                string.IsNullOrWhiteSpace(manifest.Sha256) ? null : manifest.Sha256.Trim());
        }
        catch (Exception exception)
        {
            var detail = exception.Message;
            if (manifestUrl.Contains("mineportal.local", StringComparison.OrdinalIgnoreCase))
            {
                detail =
                    "Update feed URL is still the placeholder (mineportal.local). Set a real UpdateManifestUrl in Settings when you host a latest.json feed.";
            }

            return new LauncherUpdateCheckResult(
                false,
                Constants.ApplicationVersion,
                null,
                null,
                null,
                $"Could not check for updates: {detail}");
        }
    }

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
        var destination = await DownloadPackageCoreAsync(result, cancellationToken);
        WriteApplyScripts(destination, result.AvailableVersion!);
    }

    public async Task ApplyUpdateAsync(LauncherUpdateCheckResult result, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(result.AvailableVersion))
        {
            throw new InvalidOperationException("No update version is available to apply.");
        }

        var packagePath = ResolveExistingPackagePath(result.AvailableVersion)
                          ?? await DownloadPackageCoreAsync(result, cancellationToken);

        var scripts = WriteApplyScripts(packagePath, result.AvailableVersion);
        var pid = Environment.ProcessId;
        var installDirectory = Path.GetDirectoryName(Environment.ProcessPath)
                               ?? AppContext.BaseDirectory;
        var relaunchPath = Environment.ProcessPath ?? Path.Combine(installDirectory, "MinePortal");

        StartDetachedApply(scripts, packagePath, installDirectory, relaunchPath, pid);
        ShutdownRequested?.Invoke(this, EventArgs.Empty);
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

    private async Task<string> DownloadPackageCoreAsync(
        LauncherUpdateCheckResult result,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(result.DownloadUrl) || string.IsNullOrWhiteSpace(result.AvailableVersion))
        {
            throw new InvalidOperationException("No downloadable update is available.");
        }

        var operation = downloadReporter.StartOperation(
            $"Update MinePortal {result.AvailableVersion}",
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
            var extension = Path.GetExtension(new Uri(result.DownloadUrl).AbsolutePath);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".zip";
            }

            var destination = Path.Combine(
                updatesDirectory,
                $"MinePortal-{result.AvailableVersion}{extension}");

            using var request = new HttpRequestMessage(HttpMethod.Get, result.DownloadUrl);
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

            if (!string.IsNullOrWhiteSpace(result.Sha256))
            {
                var actualHash = await ComputeSha256HexAsync(partialPath, cancellationToken);
                if (!actualHash.Equals(result.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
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
        while (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue) {
          Start-Sleep -Seconds 1
        }
        if ($Package.ToLowerInvariant().EndsWith('.zip')) {
          Expand-Archive -LiteralPath $Package -DestinationPath $InstallDir -Force
        } else {
          Copy-Item -LiteralPath $Package -Destination $InstallDir -Force
        }
        Start-Process -FilePath $Relaunch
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
