using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.FileExtractors;
using CmlLib.Core.Installers;
using CmlLib.Core.ProcessBuilder;
using MinePortal.Helpers;
using MinePortalMinecraftVersion = MinePortal.Models.Launch.MinecraftVersion;

namespace MinePortal.Services.Launch;

public sealed class CmlibMinecraftLauncherService(
    HttpClient httpClient,
    ISettingsService settingsService,
    IAuthenticationService authenticationService,
    ICurseForgeService curseForgeService,
    ILauncherDownloadReporter downloadReporter,
    IJavaService javaService,
    IAppDataPaths appDataPaths,
    IInstanceService instanceService) : IMinecraftService, ILauncherService, IJavaRuntimeInstaller, IModLoaderPreparationService, IJavaCompatibilityService
{
    public event EventHandler<LaunchProcessResult>? LaunchProcessExited;

    public async Task<IReadOnlyList<MinePortalMinecraftVersion>> GetAvailableVersionsAsync(CancellationToken cancellationToken = default)
    {
        var launcher = await CreateLauncherAsync(cancellationToken);
        var versions = await launcher.GetAllVersionsAsync(cancellationToken);

        var settings = await settingsService.LoadAsync(cancellationToken);
        return versions
            .Select(version => new MinePortalMinecraftVersion(
                version.Name,
                MapReleaseType(version.Type),
                version.ReleaseTime,
                IsVersionInstalled(launcher.MinecraftPath, version.Name),
                version.Name == versions.LatestReleaseName))
            .Where(version => ShouldShowVersion(version, settings))
            .ToList();
    }

    public async Task InstallVersionAsync(string versionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new ArgumentException("Version id is required.", nameof(versionId));
        }

        var launcher = await CreateLauncherAsync(cancellationToken);
        var operation = downloadReporter.StartOperation(
            $"Install Minecraft {versionId}",
            $"Installing Minecraft {versionId}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            await launcher.InstallAsync(
                versionId,
                CreateFileProgress(operationId),
                CreateByteProgress(operationId),
                cancellationToken);
            downloadReporter.CompleteOperation(operationId, $"Minecraft {versionId} installed.");
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Installation of Minecraft {versionId} was cancelled.");
            throw;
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
        var operation = downloadReporter.StartOperation(
            $"Metadata {versionId}",
            $"Saving Minecraft {versionId} version metadata.",
            cancellationToken);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var versions = await launcher.GetAllVersionsAsync(cancellationToken);
            await versions.GetAndSaveVersionAsync(versionId, launcher.MinecraftPath, cancellationToken);
            downloadReporter.CompleteOperation(operationId, $"Minecraft {versionId} metadata saved.");
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Metadata download for Minecraft {versionId} was cancelled.");
            throw;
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
        var operation = downloadReporter.StartOperation(
            $"Java runtime {versionId}",
            $"Installing Java runtime required by Minecraft {versionId}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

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
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Java runtime installation for Minecraft {versionId} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task<JavaCompatibilityResult> CheckAsync(
        MinecraftInstance instance,
        LauncherSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instance.MinecraftVersion))
        {
            return new JavaCompatibilityResult(
                true,
                string.Empty,
                0,
                null,
                null,
                "No Minecraft version is set for this instance.");
        }

        var launcher = CreateLauncher(NormalizeMinecraftDirectory(instance.GameDirectory, settings.MinecraftDirectory));
        var configuredJavaPath = ResolveConfiguredJavaPath(instance, settings);
        var requiredMajor = await TryGetRequiredJavaMajorAsync(launcher, instance.MinecraftVersion, cancellationToken);
        if (requiredMajor is null or <= 0)
        {
            return new JavaCompatibilityResult(
                true,
                instance.MinecraftVersion,
                0,
                null,
                configuredJavaPath,
                "No Java requirement is published for this Minecraft version.");
        }

        var effectiveJavaPath = string.IsNullOrWhiteSpace(configuredJavaPath)
            ? launcher.GetDefaultJavaPath()
            : configuredJavaPath;

        JavaInstallation? installation = null;
        if (!string.IsNullOrWhiteSpace(effectiveJavaPath))
        {
            installation = await javaService.ProbeInstallationAsync(effectiveJavaPath, cancellationToken);
        }

        if (installation is null)
        {
            var discovered = await javaService.FindInstallationsAsync(cancellationToken);
            installation = discovered.FirstOrDefault(java =>
                !string.IsNullOrWhiteSpace(effectiveJavaPath)
                && string.Equals(java.Path, effectiveJavaPath, StringComparison.OrdinalIgnoreCase));
        }

        if (installation is null)
        {
            return new JavaCompatibilityResult(
                false,
                instance.MinecraftVersion,
                requiredMajor.Value,
                null,
                effectiveJavaPath,
                $"Minecraft {instance.MinecraftVersion} requires Java {requiredMajor}. No usable Java runtime was found. Install the matching runtime from Settings or the instance editor.");
        }

        if (installation.MajorVersion < requiredMajor.Value)
        {
            return new JavaCompatibilityResult(
                false,
                instance.MinecraftVersion,
                requiredMajor.Value,
                installation.MajorVersion,
                installation.Path,
                $"Minecraft {instance.MinecraftVersion} requires Java {requiredMajor}, but Java {installation.MajorVersion} is selected. Install or choose a newer runtime.");
        }

        return new JavaCompatibilityResult(
            true,
            instance.MinecraftVersion,
            requiredMajor.Value,
            installation.MajorVersion,
            installation.Path,
            $"Java {installation.MajorVersion} satisfies the Java {requiredMajor} requirement.");
    }

    public async Task LaunchAsync(MinecraftInstance instance, LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        var compatibility = await CheckAsync(instance, settings, cancellationToken);
        if (!compatibility.IsCompatible)
        {
            throw new JavaCompatibilityException(compatibility);
        }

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
            JavaPath = ResolveConfiguredJavaPath(instance, settings),
            GameLauncherName = Constants.ApplicationName,
            GameLauncherVersion = "0.1.0",
            ExtraJvmArguments = string.IsNullOrWhiteSpace(instance.JvmArguments)
                ? []
                : [MArgument.FromCommandLine(instance.JvmArguments)],
            ScreenWidth = instance.ScreenWidth,
            ScreenHeight = instance.ScreenHeight,
            Path = launcher.MinecraftPath
        };

        var operation = downloadReporter.StartOperation(
            $"Launch {instance.Name}",
            $"Preparing {instance.Name} for launch.",
            cancellationToken);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var launchVersionId = await ResolveLaunchVersionIdAsync(
                launcher,
                instance,
                launchOptions.JavaPath,
                operationId,
                cancellationToken);

            var process = await launcher.InstallAndBuildProcessAsync(
                launchVersionId,
                launchOptions,
                CreateFileProgress(operationId),
                CreateByteProgress(operationId),
                cancellationToken);
            var launchedAt = DateTimeOffset.Now;
            var launchLogPath = StartProcessWithLogging(
                process,
                instance,
                launcher.MinecraftPath.BasePath,
                operationId,
                launchedAt);
            try
            {
                await instanceService.MarkInstanceLaunchedAsync(instance.Id, launchedAt, CancellationToken.None);
            }
            catch
            {
                // Launch already succeeded; playtime bookkeeping must not fail the launch.
            }

            downloadReporter.CompleteOperation(operationId, $"{instance.Name} process started. Log: {launchLogPath}");
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Launch preparation for {instance.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task PrepareModLoaderAsync(
        MinecraftInstance instance,
        LauncherSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type is InstanceType.Vanilla)
        {
            return;
        }

        var launcher = CreateLauncher(NormalizeMinecraftDirectory(instance.GameDirectory, settings.MinecraftDirectory));
        var javaPath = string.IsNullOrWhiteSpace(instance.JavaExecutablePath)
            ? string.IsNullOrWhiteSpace(settings.JavaExecutablePath) ? null : settings.JavaExecutablePath
            : instance.JavaExecutablePath;
        var operation = downloadReporter.StartOperation(
            $"Prepare loader {instance.Name}",
            $"Preparing loader artifacts for {instance.Name}.",
            cancellationToken);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var launchVersionId = await ResolveLaunchVersionIdAsync(
                launcher,
                instance,
                javaPath,
                operationId,
                cancellationToken);
            downloadReporter.CompleteOperation(
                operationId,
                $"{instance.Name} loader artifacts are ready for {launchVersionId}.");
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Loader preparation for {instance.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    private async Task<string> ResolveLaunchVersionIdAsync(
        MinecraftLauncher launcher,
        MinecraftInstance instance,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        return instance.Type switch
        {
            InstanceType.Vanilla => instance.MinecraftVersion,
            InstanceType.Forge => await InstallForgeLoaderAsync(
                launcher,
                instance.MinecraftVersion,
                NormalizeLoaderVersion(instance.ModLoaderVersion, "forge"),
                javaPath,
                operationId,
                cancellationToken),
            InstanceType.NeoForge => await InstallNeoForgeLoaderAsync(
                launcher,
                instance.MinecraftVersion,
                NormalizeLoaderVersion(instance.ModLoaderVersion, "neoforge"),
                javaPath,
                operationId,
                cancellationToken),
            InstanceType.CurseForge => await InstallCurseForgeLoaderAsync(
                launcher,
                instance,
                javaPath,
                operationId,
                cancellationToken),
            InstanceType.Modrinth => await InstallDeclaredLoaderAsync(
                launcher,
                instance,
                javaPath,
                operationId,
                cancellationToken),
            InstanceType.Fabric => await InstallFabricLikeLoaderAsync(
                launcher,
                "Fabric",
                new Uri($"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}/{Uri.EscapeDataString(NormalizeLoaderVersion(instance.ModLoaderVersion, "fabric"))}/profile/json"),
                operationId,
                cancellationToken),
            InstanceType.Quilt => await InstallFabricLikeLoaderAsync(
                launcher,
                "Quilt",
                new Uri($"https://meta.quiltmc.org/v3/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}/{Uri.EscapeDataString(NormalizeLoaderVersion(instance.ModLoaderVersion, "quilt"))}/profile/json"),
                operationId,
                cancellationToken),
            _ => instance.MinecraftVersion
        };
    }

    private async Task<string> InstallDeclaredLoaderAsync(
        MinecraftLauncher launcher,
        MinecraftInstance instance,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(instance.ModLoaderVersion))
        {
            throw new InvalidOperationException(
                $"Instance {instance.Name} does not declare a mod loader version.");
        }

        var loader = ParseLoaderKind(instance.ModLoaderVersion);
        return loader switch
        {
            ModLoaderKind.Forge => await InstallForgeLoaderAsync(
                launcher,
                instance.MinecraftVersion,
                NormalizeLoaderVersion(instance.ModLoaderVersion, "forge"),
                javaPath,
                operationId,
                cancellationToken),
            ModLoaderKind.NeoForge => await InstallNeoForgeLoaderAsync(
                launcher,
                instance.MinecraftVersion,
                NormalizeLoaderVersion(instance.ModLoaderVersion, "neoforge"),
                javaPath,
                operationId,
                cancellationToken),
            ModLoaderKind.Fabric => await InstallFabricLikeLoaderAsync(
                launcher,
                "Fabric",
                new Uri($"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}/{Uri.EscapeDataString(NormalizeLoaderVersion(instance.ModLoaderVersion, "fabric"))}/profile/json"),
                operationId,
                cancellationToken),
            ModLoaderKind.Quilt => await InstallFabricLikeLoaderAsync(
                launcher,
                "Quilt",
                new Uri($"https://meta.quiltmc.org/v3/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}/{Uri.EscapeDataString(NormalizeLoaderVersion(instance.ModLoaderVersion, "quilt"))}/profile/json"),
                operationId,
                cancellationToken),
            _ => throw new NotSupportedException($"Unsupported mod loader: {instance.ModLoaderVersion}.")
        };
    }

    private async Task<string> InstallCurseForgeLoaderAsync(
        MinecraftLauncher launcher,
        MinecraftInstance instance,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(instance.ModLoaderVersion))
        {
            throw new InvalidOperationException(
                $"CurseForge instance {instance.Name} does not declare a mod loader version.");
        }

        var curseForgeModLoader = await ResolveCurseForgeModLoaderAsync(
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            operationId,
            cancellationToken);
        if (curseForgeModLoader is not null && RequiresInstallerBackedInstall(curseForgeModLoader))
        {
            return await InstallCurseForgeInstallerBackedLoaderAsync(
                launcher,
                curseForgeModLoader,
                instance.MinecraftVersion,
                javaPath,
                operationId,
                cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(curseForgeModLoader?.VersionJson))
        {
            return await InstallCurseForgeModLoaderProfileAsync(
                launcher,
                curseForgeModLoader,
                instance.MinecraftVersion,
                operationId,
                cancellationToken);
        }

        var loader = ParseLoaderKind(instance.ModLoaderVersion);
        return loader switch
        {
            ModLoaderKind.Forge => await InstallForgeLoaderAsync(
                launcher,
                instance.MinecraftVersion,
                NormalizeLoaderVersion(instance.ModLoaderVersion, "forge"),
                javaPath,
                operationId,
                cancellationToken),
            ModLoaderKind.NeoForge => await InstallNeoForgeLoaderAsync(
                launcher,
                instance.MinecraftVersion,
                NormalizeLoaderVersion(instance.ModLoaderVersion, "neoforge"),
                javaPath,
                operationId,
                cancellationToken),
            ModLoaderKind.Fabric => await InstallFabricLikeLoaderAsync(
                launcher,
                "Fabric",
                new Uri($"https://meta.fabricmc.net/v2/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}/{Uri.EscapeDataString(NormalizeLoaderVersion(instance.ModLoaderVersion, "fabric"))}/profile/json"),
                operationId,
                cancellationToken),
            ModLoaderKind.Quilt => await InstallFabricLikeLoaderAsync(
                launcher,
                "Quilt",
                new Uri($"https://meta.quiltmc.org/v3/versions/loader/{Uri.EscapeDataString(instance.MinecraftVersion)}/{Uri.EscapeDataString(NormalizeLoaderVersion(instance.ModLoaderVersion, "quilt"))}/profile/json"),
                operationId,
                cancellationToken),
            _ => throw new NotSupportedException($"Unsupported CurseForge mod loader: {instance.ModLoaderVersion}.")
        };
    }

    private async Task<MinecraftModLoader?> ResolveCurseForgeModLoaderAsync(
        string minecraftVersion,
        string modLoaderVersion,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(
            operationId,
            "Resolve modloader",
            0,
            0,
            $"Resolving CurseForge modloader metadata for {modLoaderVersion}.");

        var directLoader = await curseForgeService.GetMinecraftModLoaderAsync(modLoaderVersion, cancellationToken);
        if (directLoader is not null)
        {
            return directLoader;
        }

        var loaderKind = ParseLoaderKind(modLoaderVersion);
        var loaderType = MapModLoaderType(loaderKind);
        if (loaderType == MinecraftModLoaderType.Any)
        {
            return null;
        }

        var normalizedLoaderVersion = NormalizeLoaderVersion(modLoaderVersion, LoaderPrefix(loaderKind));
        var indexes = await curseForgeService.GetMinecraftModLoadersAsync(
            minecraftVersion,
            includeAll: true,
            cancellationToken);
        var match = indexes.FirstOrDefault(index =>
            index.Type == loaderType
            && index.Name.Contains(normalizedLoaderVersion, StringComparison.OrdinalIgnoreCase))
                    ?? indexes.FirstOrDefault(index => index.Type == loaderType && index.Recommended)
                    ?? indexes.FirstOrDefault(index => index.Type == loaderType && index.Latest)
                    ?? indexes.FirstOrDefault(index => index.Type == loaderType);

        return match is null
            ? null
            : await curseForgeService.GetMinecraftModLoaderAsync(match.Name, cancellationToken);
    }

    private async Task<string> InstallCurseForgeModLoaderProfileAsync(
        MinecraftLauncher launcher,
        MinecraftModLoader modLoader,
        string fallbackMinecraftVersion,
        string operationId,
        CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(modLoader.VersionJson);
        if (!document.RootElement.TryGetProperty("id", out var idProperty))
        {
            throw new InvalidOperationException(
                $"CurseForge modloader {modLoader.Name} did not include an id in versionJson.");
        }

        var versionId = idProperty.GetString();
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new InvalidOperationException(
                $"CurseForge modloader {modLoader.Name} included an empty id in versionJson.");
        }

        var minecraftVersion = string.IsNullOrWhiteSpace(modLoader.MinecraftVersion)
            ? fallbackMinecraftVersion
            : modLoader.MinecraftVersion;
        await launcher.InstallAsync(
            minecraftVersion,
            CreateFileProgress(operationId),
            CreateByteProgress(operationId),
            cancellationToken);

        var versionDirectory = Path.Combine(launcher.MinecraftPath.Versions, versionId);
        Directory.CreateDirectory(versionDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(versionDirectory, $"{versionId}.json"),
            modLoader.VersionJson,
            cancellationToken);

        downloadReporter.ReportTaskProgress(
            operationId,
            "Install modloader profile",
            0,
            0,
            $"Installed CurseForge modloader profile {versionId}.");

        return versionId;
    }

    private async Task<string> InstallCurseForgeInstallerBackedLoaderAsync(
        MinecraftLauncher launcher,
        MinecraftModLoader modLoader,
        string fallbackMinecraftVersion,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        var minecraftVersion = string.IsNullOrWhiteSpace(modLoader.MinecraftVersion)
            ? fallbackMinecraftVersion
            : modLoader.MinecraftVersion;
        var loaderKind = modLoader.Type switch
        {
            MinecraftModLoaderType.Forge => ModLoaderKind.Forge,
            MinecraftModLoaderType.NeoForge => ModLoaderKind.NeoForge,
            _ => ParseLoaderKind(modLoader.Name)
        };

        downloadReporter.ReportTaskProgress(
            operationId,
            "Install modloader",
            0,
            0,
            $"CurseForge marked {modLoader.Name} as installer-backed; checking generated loader files.");

        return loaderKind switch
        {
            ModLoaderKind.Forge => await InstallForgeLoaderAsync(
                launcher,
                minecraftVersion,
                NormalizeLoaderVersion(modLoader.Name, "forge"),
                javaPath,
                operationId,
                cancellationToken),
            ModLoaderKind.NeoForge => await InstallNeoForgeLoaderAsync(
                launcher,
                minecraftVersion,
                NormalizeLoaderVersion(modLoader.Name, "neoforge"),
                javaPath,
                operationId,
                cancellationToken),
            _ => throw new NotSupportedException(
                $"CurseForge modloader {modLoader.Name} uses installer method {modLoader.InstallMethod}, but MinePortal does not know how to install loader type {modLoader.Type}.")
        };
    }

    private async Task<string> InstallForgeLoaderAsync(
        MinecraftLauncher launcher,
        string minecraftVersion,
        string forgeVersion,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(
            operationId,
            "Install Forge",
            0,
            0,
            $"Installing Forge {forgeVersion} for Minecraft {minecraftVersion}.");

        var versionId = $"{minecraftVersion}-forge-{forgeVersion}";
        if (IsForgeInstallComplete(launcher.MinecraftPath, minecraftVersion, forgeVersion, out var installedVersionId))
        {
            return installedVersionId;
        }

        await launcher.InstallAsync(
            minecraftVersion,
            CreateFileProgress(operationId),
            CreateByteProgress(operationId),
            cancellationToken);

        var installerUri = new Uri(
            $"https://maven.minecraftforge.net/net/minecraftforge/forge/{Uri.EscapeDataString(minecraftVersion)}-{Uri.EscapeDataString(forgeVersion)}/forge-{Uri.EscapeDataString(minecraftVersion)}-{Uri.EscapeDataString(forgeVersion)}-installer.jar");

        return await InstallLoaderFromInstallerJarAsync(
            launcher,
            "Forge",
            installerUri,
            versionId,
            javaPath,
            operationId,
            cancellationToken);
    }

    private async Task<string> InstallNeoForgeLoaderAsync(
        MinecraftLauncher launcher,
        string minecraftVersion,
        string neoForgeVersion,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(
            operationId,
            "Install NeoForge",
            0,
            0,
            $"Installing NeoForge {neoForgeVersion} for Minecraft {minecraftVersion}.");

        var versionId = $"neoforge-{neoForgeVersion}";
        if (IsNeoForgeInstallComplete(launcher.MinecraftPath, neoForgeVersion))
        {
            return versionId;
        }

        await launcher.InstallAsync(
            minecraftVersion,
            CreateFileProgress(operationId),
            CreateByteProgress(operationId),
            cancellationToken);

        var installerUri = new Uri(
            $"https://maven.neoforged.net/releases/net/neoforged/neoforge/{Uri.EscapeDataString(neoForgeVersion)}/neoforge-{Uri.EscapeDataString(neoForgeVersion)}-installer.jar");

        return await InstallLoaderFromInstallerJarAsync(
            launcher,
            "NeoForge",
            installerUri,
            versionId,
            javaPath,
            operationId,
            cancellationToken);
    }

    private async Task<string> InstallFabricLikeLoaderAsync(
        MinecraftLauncher launcher,
        string loaderName,
        Uri profileUri,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(
            operationId,
            $"Install {loaderName}",
            0,
            0,
            $"Installing {loaderName} loader profile.");

        using var timeout = HttpRequestTimeouts.CreateLinked(cancellationToken, HttpRequestTimeouts.MinecraftMetadata);
        using var response = await httpClient.GetAsync(profileUri, timeout.Token);
        var profileJson = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"{loaderName} metadata request failed with {(int)response.StatusCode} {response.ReasonPhrase}: {profileJson}");
        }

        using var document = JsonDocument.Parse(profileJson);
        if (!document.RootElement.TryGetProperty("id", out var idProperty))
        {
            throw new InvalidOperationException($"{loaderName} profile metadata did not include a version id.");
        }

        var versionId = idProperty.GetString();
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new InvalidOperationException($"{loaderName} profile metadata included an empty version id.");
        }

        var versionDirectory = Path.Combine(launcher.MinecraftPath.Versions, versionId);
        Directory.CreateDirectory(versionDirectory);
        await File.WriteAllTextAsync(
            Path.Combine(versionDirectory, $"{versionId}.json"),
            profileJson,
            cancellationToken);

        return versionId;
    }

    private async Task<string> InstallLoaderFromInstallerJarAsync(
        MinecraftLauncher launcher,
        string loaderName,
        Uri installerUri,
        string expectedVersionId,
        string? javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        var installerDirectory = Path.Combine(Path.GetTempPath(), Constants.ApplicationName, "loaders");
        Directory.CreateDirectory(installerDirectory);

        var installerPath = Path.Combine(installerDirectory, Path.GetFileName(installerUri.LocalPath));
        await DownloadInstallerAsync(installerUri, installerPath, operationId, cancellationToken);

        var existingVersionJsonPaths = GetVersionJsonPaths(launcher.MinecraftPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        EnsureLauncherProfilesFile(launcher.MinecraftPath.BasePath);
        await RunInstallerJarAsync(
            loaderName,
            installerPath,
            launcher.MinecraftPath.BasePath,
            ResolveJavaPath(launcher, javaPath),
            operationId,
            cancellationToken);

        if (IsVersionInstalled(launcher.MinecraftPath, expectedVersionId))
        {
            return expectedVersionId;
        }

        var installedVersionId = FindInstalledLoaderVersionId(
            launcher.MinecraftPath,
            existingVersionJsonPaths,
            loaderName,
            expectedVersionId);

        return installedVersionId
               ?? throw new InvalidOperationException(
                   $"{loaderName} installer completed but MinePortal could not find an installed loader profile for {expectedVersionId}.");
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

    private async Task DownloadInstallerAsync(
        Uri installerUri,
        string destinationPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(
            operationId,
            "Download loader installer",
            0,
            0,
            $"Downloading loader installer from {installerUri.Host}.");

        using var response = await httpClient.GetAsync(installerUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException(
                $"Loader installer download failed with {(int)response.StatusCode} {response.ReasonPhrase}: {body}");
        }

        var partialPath = $"{destinationPath}.mineportal-part-{Guid.NewGuid():N}";
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
            {
                await input.CopyToAsync(output, cancellationToken);
            }

            File.Move(partialPath, destinationPath, overwrite: true);
        }
        finally
        {
            File.Delete(partialPath);
        }
    }

    private async Task RunInstallerJarAsync(
        string loaderName,
        string installerPath,
        string minecraftDirectory,
        string javaPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(
            operationId,
            $"Run {loaderName} installer",
            0,
            0,
            $"Running {loaderName} installer.");

        var startInfo = new ProcessStartInfo
        {
            FileName = javaPath,
            WorkingDirectory = minecraftDirectory,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-jar");
        startInfo.ArgumentList.Add(installerPath);
        startInfo.ArgumentList.Add("--installClient");
        startInfo.ArgumentList.Add(minecraftDirectory);

        using var process = Process.Start(startInfo)
                            ?? throw new InvalidOperationException($"{loaderName} installer process could not be started.");
        var standardOutputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var standardErrorTask = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // The installer exited between the state check and the kill request.
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await ObserveCancelledOutputAsync(standardOutputTask, standardErrorTask);

            throw;
        }
        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;

        ReportInstallerOutput(operationId, loaderName, standardOutput, standardError);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{loaderName} installer exited with code {process.ExitCode}: {LastNonEmptyLine(standardError) ?? LastNonEmptyLine(standardOutput) ?? "No installer output."}");
        }
    }

    private static async Task ObserveCancelledOutputAsync(params Task<string>[] outputTasks)
    {
        try
        {
            await Task.WhenAll(outputTasks);
        }
        catch (Exception)
        {
            // Output reads can be cancelled or interrupted when the process is terminated.
        }
    }

    private static string? ResolveConfiguredJavaPath(MinecraftInstance instance, LauncherSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(instance.JavaExecutablePath))
        {
            return instance.JavaExecutablePath;
        }

        return string.IsNullOrWhiteSpace(settings.JavaExecutablePath) ? null : settings.JavaExecutablePath;
    }

    private static async Task<int?> TryGetRequiredJavaMajorAsync(
        MinecraftLauncher launcher,
        string versionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var version = await launcher.GetVersionAsync(versionId, cancellationToken);
            var javaVersion = version.JavaVersion;
            if (javaVersion is null || string.IsNullOrWhiteSpace(javaVersion.MajorVersion))
            {
                return null;
            }

            return int.TryParse(javaVersion.MajorVersion, out var majorVersion) && majorVersion > 0
                ? majorVersion
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static string ResolveJavaPath(MinecraftLauncher launcher, string? configuredJavaPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredJavaPath))
        {
            return configuredJavaPath;
        }

        var launcherJavaPath = launcher.GetDefaultJavaPath();
        return string.IsNullOrWhiteSpace(launcherJavaPath) ? "java" : launcherJavaPath;
    }

    private static IEnumerable<string> GetVersionJsonPaths(MinecraftPath path)
    {
        return Directory.Exists(path.Versions)
            ? Directory.EnumerateFiles(path.Versions, "*.json", SearchOption.AllDirectories)
            : [];
    }

    private static string? FindInstalledLoaderVersionId(
        MinecraftPath path,
        ISet<string> existingVersionJsonPaths,
        string loaderName,
        string expectedVersionId)
    {
        var loaderToken = loaderName.Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        return GetVersionJsonPaths(path)
            .Where(versionJsonPath => !existingVersionJsonPaths.Contains(versionJsonPath))
            .Select(versionJsonPath => new FileInfo(versionJsonPath))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => Path.GetFileNameWithoutExtension(file.Name))
            .FirstOrDefault(versionId =>
                versionId.Equals(expectedVersionId, StringComparison.OrdinalIgnoreCase)
                || versionId.Contains(expectedVersionId, StringComparison.OrdinalIgnoreCase)
                || versionId.Contains(loaderToken, StringComparison.OrdinalIgnoreCase));
    }

    private void ReportInstallerOutput(string operationId, string loaderName, string standardOutput, string standardError)
    {
        var output = LastNonEmptyLine(standardError) ?? LastNonEmptyLine(standardOutput);
        if (output is null)
        {
            return;
        }

        downloadReporter.ReportTaskProgress(
            operationId,
            $"{loaderName} installer",
            0,
            0,
            output);
    }

    private static string? LastNonEmptyLine(string text)
    {
        return text
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();
    }

    private string StartProcessWithLogging(
        Process process,
        MinecraftInstance instance,
        string minecraftDirectory,
        string operationId,
        DateTimeOffset startedAt)
    {
        var logPath = LaunchLogPath.Create(instance.Name, minecraftDirectory);
        var writer = new StreamWriter(logPath, append: false, Encoding.UTF8)
        {
            AutoFlush = true
        };
        var writerGate = new object();
        var writerClosed = false;

        void WriteLaunchLogLine(string line)
        {
            lock (writerGate)
            {
                if (!writerClosed)
                {
                    writer.WriteLine(line);
                }
            }
        }

        WriteLaunchLogLine($"MinePortal launch log for {instance.Name}");
        WriteLaunchLogLine($"Instance: {instance.Id}");
        WriteLaunchLogLine($"Started: {startedAt:O}");
        WriteLaunchLogLine(string.Empty);

        process.StartInfo.UseShellExecute = false;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.StartInfo.CreateNoWindow = true;
        process.EnableRaisingEvents = true;
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is not null)
            {
                WriteLaunchLogLine(args.Data);
            }
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is not null)
            {
                WriteLaunchLogLine(args.Data);
            }
        };
        process.Exited += (_, _) =>
        {
            var exitCode = process.ExitCode;
            var endedAt = DateTimeOffset.Now;
            var duration = endedAt - startedAt;
            if (duration < TimeSpan.Zero)
            {
                duration = TimeSpan.Zero;
            }

            lock (writerGate)
            {
                if (writerClosed)
                {
                    return;
                }

                writer.WriteLine();
                writer.WriteLine($"Exited: {endedAt:O}");
                writer.WriteLine($"Duration: {duration}");
                writer.WriteLine($"Exit code: {exitCode}");
                writerClosed = true;
                writer.Dispose();
            }

            _ = PersistPlaySessionAsync(instance.Id, duration, endedAt);

            LaunchProcessExited?.Invoke(
                this,
                new LaunchProcessResult(instance.Id, instance.Name, exitCode, logPath, startedAt, duration));
            process.Dispose();
        };

        if (!process.Start())
        {
            lock (writerGate)
            {
                writerClosed = true;
                writer.Dispose();
            }

            throw new InvalidOperationException("Minecraft process could not be started.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        downloadReporter.ReportTaskProgress(
            operationId,
            "Launch log",
            0,
            0,
            $"Writing launch log to {logPath}.");

        return logPath;
    }

    private async Task PersistPlaySessionAsync(string instanceId, TimeSpan duration, DateTimeOffset endedAt)
    {
        try
        {
            await instanceService.RecordPlaySessionAsync(instanceId, duration, endedAt);
        }
        catch
        {
            // Playtime persistence must not affect process teardown.
        }
    }

    private static void EnsureLauncherProfilesFile(string minecraftDirectory)
    {
        var launcherProfilesPath = Path.Combine(minecraftDirectory, "launcher_profiles.json");
        if (File.Exists(launcherProfilesPath))
        {
            return;
        }

        File.WriteAllText(
            launcherProfilesPath,
            """
            {
              "profiles": {},
              "settings": {},
              "version": 3
            }
            """);
    }

    private static bool IsNeoForgeInstallComplete(MinecraftPath path, string neoForgeVersion)
    {
        var versionId = $"neoforge-{neoForgeVersion}";
        return IsVersionInstalled(path, versionId)
               && File.Exists(Path.Combine(
                   path.Library,
                   "net",
                   "neoforged",
                   "neoforge",
                   neoForgeVersion,
                   $"neoforge-{neoForgeVersion}-client.jar"))
               && File.Exists(Path.Combine(
                   path.Library,
                   "net",
                   "neoforged",
                   "neoforge",
                   neoForgeVersion,
                   $"neoforge-{neoForgeVersion}-universal.jar"));
    }

    private static bool IsForgeInstallComplete(
        MinecraftPath path,
        string minecraftVersion,
        string forgeVersion,
        out string installedVersionId)
    {
        var modernVersionId = $"{minecraftVersion}-forge-{forgeVersion}";
        var legacyVersionId = $"forge-{forgeVersion}";
        var forgeLibraryDirectory = Path.Combine(
            path.Library,
            "net",
            "minecraftforge",
            "forge",
            $"{minecraftVersion}-{forgeVersion}");
        var hasForgeLibraries = Directory.Exists(forgeLibraryDirectory)
                                && Directory.EnumerateFiles(forgeLibraryDirectory, "*.jar").Any();

        if (IsVersionInstalled(path, modernVersionId) && hasForgeLibraries)
        {
            installedVersionId = modernVersionId;
            return true;
        }

        if (IsVersionInstalled(path, legacyVersionId) && hasForgeLibraries)
        {
            installedVersionId = legacyVersionId;
            return true;
        }

        installedVersionId = modernVersionId;
        return false;
    }

    private static ModLoaderKind ParseLoaderKind(string modLoaderVersion)
    {
        var normalized = modLoaderVersion.Trim().ToLowerInvariant();
        if (normalized.StartsWith("neoforge", StringComparison.Ordinal))
        {
            return ModLoaderKind.NeoForge;
        }

        if (normalized.StartsWith("forge", StringComparison.Ordinal))
        {
            return ModLoaderKind.Forge;
        }

        if (normalized.StartsWith("fabric", StringComparison.Ordinal))
        {
            return ModLoaderKind.Fabric;
        }

        if (normalized.StartsWith("quilt", StringComparison.Ordinal))
        {
            return ModLoaderKind.Quilt;
        }

        return ModLoaderKind.Unknown;
    }

    private static string NormalizeLoaderVersion(string? modLoaderVersion, string loaderName)
    {
        if (string.IsNullOrWhiteSpace(modLoaderVersion))
        {
            throw new InvalidOperationException($"{loaderName} version is required.");
        }

        var normalized = modLoaderVersion.Trim();
        var loaderJarPrefix = $"{loaderName}-loader-";
        if (normalized.StartsWith(loaderJarPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return normalized[loaderJarPrefix.Length..].Trim();
        }

        var hyphenPrefix = $"{loaderName}-";
        if (normalized.StartsWith(hyphenPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return normalized[hyphenPrefix.Length..].Trim();
        }

        if (normalized.StartsWith(loaderName, StringComparison.OrdinalIgnoreCase))
        {
            return normalized[loaderName.Length..].TrimStart(' ', '-', '_');
        }

        return normalized;
    }

    private static MinecraftModLoaderType MapModLoaderType(ModLoaderKind loaderKind)
    {
        return loaderKind switch
        {
            ModLoaderKind.Forge => MinecraftModLoaderType.Forge,
            ModLoaderKind.NeoForge => MinecraftModLoaderType.NeoForge,
            ModLoaderKind.Fabric => MinecraftModLoaderType.Fabric,
            ModLoaderKind.Quilt => MinecraftModLoaderType.Quilt,
            _ => MinecraftModLoaderType.Any
        };
    }

    private static string LoaderPrefix(ModLoaderKind loaderKind)
    {
        return loaderKind switch
        {
            ModLoaderKind.Forge => "forge",
            ModLoaderKind.NeoForge => "neoforge",
            ModLoaderKind.Fabric => "fabric",
            ModLoaderKind.Quilt => "quilt",
            _ => "modloader"
        };
    }

    private static bool RequiresInstallerBackedInstall(MinecraftModLoader modLoader)
    {
        return modLoader.InstallMethod is MinecraftModLoaderInstallMethod.ForgeInstaller
                   or MinecraftModLoaderInstallMethod.ForgeInstallerV2
                   or MinecraftModLoaderInstallMethod.NeoForgeInstaller
               || (!string.IsNullOrWhiteSpace(modLoader.InstallProfileJson)
                   && modLoader.Type is MinecraftModLoaderType.Forge or MinecraftModLoaderType.NeoForge);
    }

    private static bool IsVersionInstalled(MinecraftPath path, string versionId)
    {
        return File.Exists(path.GetVersionJsonPath(versionId));
    }

    internal static MinecraftReleaseType MapReleaseType(string? type) =>
        type?.ToLowerInvariant() switch
        {
            "release" => MinecraftReleaseType.Release,
            "snapshot" => MinecraftReleaseType.Snapshot,
            "old_beta" => MinecraftReleaseType.OldBeta,
            "old-alpha" => MinecraftReleaseType.OldAlpha,
            "old_alpha" => MinecraftReleaseType.OldAlpha,
            _ => MinecraftReleaseType.Release
        };

    internal static bool ShouldShowVersion(MinecraftVersion version, LauncherSettings settings) =>
        (settings.ShowSnapshotVersions || version.Type != MinecraftReleaseType.Snapshot)
        && (settings.ShowHistoricalVersions
            || version.Type is not (MinecraftReleaseType.OldBeta or MinecraftReleaseType.OldAlpha));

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
        return new InlineProgress<InstallerProgressChangedEventArgs>(args =>
            downloadReporter.ReportTaskProgress(
                operationId,
                string.IsNullOrWhiteSpace(args.Name) ? "Minecraft files" : args.Name,
                args.ProgressedTasks,
                args.TotalTasks,
                $"{args.EventType}: {args.ProgressedTasks}/{args.TotalTasks}"));
    }

    private IProgress<ByteProgress> CreateByteProgress(string operationId)
    {
        return new InlineProgress<ByteProgress>(progress =>
            downloadReporter.ReportByteProgress(
                operationId,
                progress.ProgressedBytes,
                progress.TotalBytes));
    }

    // Progress<T> posts every report to the SynchronizationContext it was created on (the UI thread),
    // and CmlLib reports thousands of file/byte events per install. The download reporter is
    // thread-safe, so report inline on the calling thread instead.
    private sealed class InlineProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }

    private enum ModLoaderKind
    {
        Unknown,
        Forge,
        NeoForge,
        Fabric,
        Quilt
    }
}
