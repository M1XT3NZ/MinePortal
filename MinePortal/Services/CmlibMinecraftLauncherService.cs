using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.FileExtractors;
using CmlLib.Core.Installers;
using CmlLib.Core.ProcessBuilder;
using MinePortal.Helpers;
using MinePortal.Models;
using MinePortalMinecraftVersion = MinePortal.Models.MinecraftVersion;

namespace MinePortal.Services;

public sealed class CmlibMinecraftLauncherService(
    HttpClient httpClient,
    ISettingsService settingsService,
    IAuthenticationService authenticationService,
    ILauncherDownloadReporter downloadReporter,
    IAppDataPaths appDataPaths) : IMinecraftService, ILauncherService, IJavaRuntimeInstaller
{
    public async Task<IReadOnlyList<MinePortalMinecraftVersion>> GetAvailableVersionsAsync(CancellationToken cancellationToken = default)
    {
        var launcher = await CreateLauncherAsync(cancellationToken);
        var versions = await launcher.GetAllVersionsAsync(cancellationToken);

        return versions
            .Select(version => new MinePortalMinecraftVersion(
                version.Name,
                MapReleaseType(version.Type),
                version.ReleaseTime,
                IsVersionInstalled(launcher.MinecraftPath, version.Name),
                version.Name == versions.LatestReleaseName))
            .ToList();
    }

    public async Task InstallVersionAsync(string versionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new ArgumentException("Version id is required.", nameof(versionId));
        }

        var launcher = await CreateLauncherAsync(cancellationToken);
        var operationId = downloadReporter.StartOperation(
            $"Install Minecraft {versionId}",
            $"Installing Minecraft {versionId}.");

        try
        {
            await launcher.InstallAsync(
                versionId,
                CreateFileProgress(operationId),
                CreateByteProgress(operationId),
                cancellationToken);
            downloadReporter.CompleteOperation(operationId, $"Minecraft {versionId} installed.");
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task DownloadVersionMetadataAsync(string versionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new ArgumentException("Version id is required.", nameof(versionId));
        }

        var launcher = await CreateLauncherAsync(cancellationToken);
        var operationId = downloadReporter.StartOperation(
            $"Metadata {versionId}",
            $"Saving Minecraft {versionId} version metadata.");

        var versions = await launcher.GetAllVersionsAsync(cancellationToken);
        try
        {
            await versions.GetAndSaveVersionAsync(versionId, launcher.MinecraftPath, cancellationToken);
            downloadReporter.CompleteOperation(operationId, $"Minecraft {versionId} metadata saved.");
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task InstallRecommendedRuntimeAsync(CancellationToken cancellationToken = default)
    {
        var launcher = await CreateLauncherAsync(cancellationToken);
        var versions = await launcher.GetAllVersionsAsync(cancellationToken);
        var latestReleaseName = versions.LatestReleaseName
                                ?? versions.FirstOrDefault(version => string.Equals(version.Type, "release", StringComparison.OrdinalIgnoreCase))?.Name
                                ?? versions.FirstOrDefault()?.Name;

        if (string.IsNullOrWhiteSpace(latestReleaseName))
        {
            throw new InvalidOperationException("No Minecraft version is available for Java runtime installation.");
        }

        await InstallRuntimeForVersionAsync(latestReleaseName, cancellationToken);
    }

    public async Task InstallRuntimeForVersionAsync(string versionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new ArgumentException("Version id is required.", nameof(versionId));
        }

        var launcher = await CreateLauncherAsync(cancellationToken);
        var operationId = downloadReporter.StartOperation(
            $"Java runtime {versionId}",
            $"Installing Java runtime required by Minecraft {versionId}.");

        try
        {
            var version = await launcher.GetVersionAsync(versionId, cancellationToken);
            var extractor = new JavaFileExtractor(httpClient, launcher.JavaPathResolver);
            var files = await extractor.Extract(
                launcher.MinecraftPath,
                version,
                launcher.RulesContext,
                cancellationToken);

            await launcher.GameInstaller.Install(
                files,
                CreateFileProgress(operationId),
                CreateByteProgress(operationId),
                cancellationToken);

            downloadReporter.CompleteOperation(operationId, $"Java runtime for Minecraft {versionId} installed.");
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task LaunchAsync(MinecraftInstance instance, LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        var launcher = CreateLauncher(NormalizeMinecraftDirectory(instance.GameDirectory, settings.MinecraftDirectory));
        var account = await authenticationService.GetCurrentAccountAsync(cancellationToken);
        var session = CreateSession(account);

        var launchOptions = new MLaunchOption
        {
            Session = session,
            MinimumRamMb = Math.Max(512, instance.MinimumRamMb > 0 ? instance.MinimumRamMb : settings.MinimumRamMb),
            MaximumRamMb = Math.Max(
                instance.MinimumRamMb > 0 ? instance.MinimumRamMb : settings.MinimumRamMb,
                instance.MaximumRamMb > 0 ? instance.MaximumRamMb : settings.MaximumRamMb),
            JavaPath = string.IsNullOrWhiteSpace(instance.JavaExecutablePath)
                ? string.IsNullOrWhiteSpace(settings.JavaExecutablePath) ? null : settings.JavaExecutablePath
                : instance.JavaExecutablePath,
            GameLauncherName = Constants.ApplicationName,
            GameLauncherVersion = "0.1.0",
            ExtraJvmArguments = string.IsNullOrWhiteSpace(instance.JvmArguments)
                ? []
                : [MArgument.FromCommandLine(instance.JvmArguments)],
            ScreenWidth = instance.ScreenWidth,
            ScreenHeight = instance.ScreenHeight,
            Path = launcher.MinecraftPath
        };

        var operationId = downloadReporter.StartOperation(
            $"Launch {instance.Name}",
            $"Preparing {instance.Name} for launch.");

        try
        {
            var process = await launcher.InstallAndBuildProcessAsync(
                instance.MinecraftVersion,
                launchOptions,
                CreateFileProgress(operationId),
                CreateByteProgress(operationId),
                cancellationToken);
            process.Start();
            downloadReporter.CompleteOperation(operationId, $"{instance.Name} process started.");
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    private async Task<MinecraftLauncher> CreateLauncherAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsService.LoadAsync(cancellationToken);
        return CreateLauncher(NormalizeMinecraftDirectory(settings.MinecraftDirectory));
    }

    private MinecraftLauncher CreateLauncher(string minecraftDirectory)
    {
        var path = new MinecraftPath(minecraftDirectory);
        path.CreateDirs();

        var parameters = MinecraftLauncherParameters.CreateDefault(path, httpClient);
        return new MinecraftLauncher(parameters);
    }

    private string NormalizeMinecraftDirectory(string? minecraftDirectory)
    {
        return string.IsNullOrWhiteSpace(minecraftDirectory)
            ? appDataPaths.MinecraftDirectory
            : minecraftDirectory;
    }

    private string NormalizeMinecraftDirectory(string? instanceDirectory, string? settingsDirectory)
    {
        if (!string.IsNullOrWhiteSpace(instanceDirectory))
        {
            return instanceDirectory;
        }

        return NormalizeMinecraftDirectory(settingsDirectory);
    }

    private static bool IsVersionInstalled(MinecraftPath path, string versionId)
    {
        return File.Exists(path.GetVersionJsonPath(versionId));
    }

    private static MinecraftReleaseType MapReleaseType(string? type)
    {
        return type?.ToLowerInvariant() switch
        {
            "release" => MinecraftReleaseType.Release,
            "snapshot" => MinecraftReleaseType.Snapshot,
            "old_beta" => MinecraftReleaseType.OldBeta,
            "old-alpha" => MinecraftReleaseType.OldAlpha,
            "old_alpha" => MinecraftReleaseType.OldAlpha,
            _ => MinecraftReleaseType.Release
        };
    }

    private static MSession CreateSession(Account? account)
    {
        if (account is not null
            && !string.IsNullOrWhiteSpace(account.MinecraftAccessToken)
            && !string.IsNullOrWhiteSpace(account.Id)
            && account.MinecraftAccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
        {
            return new MSession(account.Username, account.MinecraftAccessToken, account.Id)
            {
                Xuid = account.Xuid,
                UserType = "msa"
            };
        }

        return MSession.CreateOfflineSession(account?.Username ?? "MinePortalPlayer");
    }

    private IProgress<InstallerProgressChangedEventArgs> CreateFileProgress(string operationId)
    {
        return new Progress<InstallerProgressChangedEventArgs>(args =>
            downloadReporter.ReportTaskProgress(
                operationId,
                string.IsNullOrWhiteSpace(args.Name) ? "Minecraft files" : args.Name,
                args.ProgressedTasks,
                args.TotalTasks,
                $"{args.EventType}: {args.ProgressedTasks}/{args.TotalTasks}"));
    }

    private IProgress<ByteProgress> CreateByteProgress(string operationId)
    {
        return new Progress<ByteProgress>(progress =>
            downloadReporter.ReportByteProgress(
                operationId,
                progress.ProgressedBytes,
                progress.TotalBytes));
    }
}
