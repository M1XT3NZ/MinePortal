using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using MinePortal.Helpers;

namespace MinePortal.Services.Content;

public sealed class CurseForgeService(
    HttpClient httpClient,
    IAppDataPaths appDataPaths,
    IInstanceService instanceService,
    IInstanceIconCacheService iconCacheService,
    ILauncherDownloadReporter downloadReporter,
    ISettingsService settingsService) : ICurseForgeService
{
    private const string BaseUrl = "https://api.curseforge.com";
    private const int MinecraftGameId = 432;
    private const int MinecraftModpacksClassId = 4471;
    private const int MinecraftModsClassId = 6;
    private const int MinecraftResourcePacksClassId = 12;
    private const int MinecraftShadersClassId = 6552;
    private const int CurseForgeRequiredDependencyRelationType = 3;
    private const int CurseForgeFileReleaseTypeRelease = 1;
    private const int MaxParallelModDownloads = 8;
    private const string DeveloperApiKeyEnvironmentVariable = "MINEPORTAL_CURSEFORGE_API_KEY";
    private const string ManifestSnapshotFileName = "mineportal-curseforge-manifest.json";
    private const string ManagedFilesSnapshotFileName = "mineportal-curseforge-files.json";
    private const string ModpackCategoriesCacheFileName = "curseforge-modpack-categories.json";

    // App/developer configuration. CurseForge API keys must not be exposed in
    // user-facing settings. For local/CI override, set MINEPORTAL_CURSEFORGE_API_KEY.
    private const string BundledCurseForgeApiKey = "$2a$10$Qn3W7Ucej3XgwlevZgR5nu41DHZR79XXQgAeFRxUDWKc150RXo5wa";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] FallbackModpackCategories =
        ["Adventure", "Exploration", "Kitchen Sink", "Magic", "Quests", "RPG", "Tech", "Vanilla+"];

    private IReadOnlyDictionary<string, int>? _modpackCategoryIdsByName;
    private IReadOnlyList<string>? _modpackCategoryNames;

    public async Task<IReadOnlyList<string>> GetModpackCategoriesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureModpackCategoriesLoadedAsync(cancellationToken);
        return _modpackCategoryNames ?? FallbackModpackCategories;
    }

    public async Task<IReadOnlyList<Modpack>> SearchModpacksAsync(
        string query,
        string? category,
        int offset = 0,
        int pageSize = 25,
        string? minecraftVersion = null,
        string? modLoader = null,
        CancellationToken cancellationToken = default)
    {
        var apiKey = GetApiKey();
        await EnsureModpackCategoriesLoadedAsync(cancellationToken);
        var categoryId = ResolveModpackCategoryId(category);
        var searchFilter = categoryId is null
            ? NormalizeSearchFilter(query, category)
            : (query ?? string.Empty).Trim();
        var safePageSize = Math.Clamp(pageSize, 1, 50);
        var safeOffset = Math.Max(0, offset);
        var parameters = new Dictionary<string, string?>
        {
            ["gameId"] = MinecraftGameId.ToString(),
            ["classId"] = MinecraftModpacksClassId.ToString(),
            ["searchFilter"] = searchFilter,
            ["sortField"] = "2",
            ["sortOrder"] = "desc",
            ["pageSize"] = safePageSize.ToString(),
            ["index"] = safeOffset.ToString()
        };

        if (categoryId is > 0)
        {
            parameters["categoryId"] = categoryId.Value.ToString();
        }

        if (!string.IsNullOrWhiteSpace(minecraftVersion)
            && !minecraftVersion.Equals("Any", StringComparison.OrdinalIgnoreCase))
        {
            parameters["gameVersion"] = minecraftVersion.Trim();
        }

        var loaderType = string.IsNullOrWhiteSpace(modLoader)
                         || modLoader.Equals("Any", StringComparison.OrdinalIgnoreCase)
            ? null
            : MapModLoaderType(modLoader);
        if (!string.IsNullOrWhiteSpace(loaderType))
        {
            parameters["modLoaderType"] = loaderType;
        }

        var uri = BuildUri("/v1/mods/search", parameters);

        using var request = CreateRequest(HttpMethod.Get, uri, apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeMod>>(response, cancellationToken);

        return payload.Data
            .Select(MapModpack)
            .Where(pack => pack.CurseForgeProjectId > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<ContentMod>> SearchModsAsync(
        string query,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default)
    {
        return await SearchContentAsync(
            query,
            MinecraftModsClassId,
            minecraftVersion,
            modLoader,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ContentMod>> SearchContentAsync(
        string query,
        int classId,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default)
    {
        var apiKey = GetApiKey();
        var searchFilter = string.IsNullOrWhiteSpace(query) ? string.Empty : query.Trim();
        var parameters = new Dictionary<string, string?>
        {
            ["gameId"] = MinecraftGameId.ToString(),
            ["classId"] = classId.ToString(),
            ["searchFilter"] = searchFilter,
            ["sortField"] = "2",
            ["sortOrder"] = "desc",
            ["pageSize"] = "25"
        };

        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            parameters["gameVersion"] = minecraftVersion.Trim();
        }

        if (!string.IsNullOrWhiteSpace(modLoader))
        {
            parameters["modLoaderType"] = MapModLoaderType(modLoader);
        }

        var uri = BuildUri("/v1/mods/search", parameters);
        using var request = CreateRequest(HttpMethod.Get, uri, apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeMod>>(response, cancellationToken);

        return payload.Data
            .Select(MapContentMod)
            .Where(mod => mod.CurseForgeProjectId > 0)
            .ToList();
    }

    public async Task<IReadOnlyList<ContentModFile>> GetModFilesAsync(
        int projectId,
        string? minecraftVersion,
        CancellationToken cancellationToken = default)
    {
        if (projectId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(projectId));
        }

        var apiKey = GetApiKey();
        var parameters = new Dictionary<string, string?>
        {
            ["pageSize"] = "50"
        };
        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            parameters["gameVersion"] = minecraftVersion.Trim();
        }

        var uri = BuildUri($"/v1/mods/{projectId}/files", parameters);
        using var request = CreateRequest(HttpMethod.Get, uri, apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeFile>>(response, cancellationToken);

        return payload.Data
            .Select(MapContentModFile)
            .ToList();
    }

    public async Task<ContentInstallResult> InstallModAsync(
        MinecraftInstance instance,
        ContentMod mod,
        ContentModFile file,
        InstanceContentCategory category = InstanceContentCategory.Mods,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new InvalidOperationException("The instance game directory is missing.");
        }

        if (mod.CurseForgeProjectId <= 0 || !int.TryParse(file.Id, out var primaryFileId) || primaryFileId <= 0)
        {
            throw new InvalidOperationException("The selected CurseForge file is invalid.");
        }

        var apiKey = GetApiKey();
        var gameDirectory = Path.GetFullPath(instance.GameDirectory);
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        var primaryDirectory = category switch
        {
            InstanceContentCategory.ResourcePacks => Path.Combine(gameDirectory, "resourcepacks"),
            InstanceContentCategory.ShaderPacks => Path.Combine(gameDirectory, "shaderpacks"),
            _ => modsDirectory
        };
        Directory.CreateDirectory(primaryDirectory);
        Directory.CreateDirectory(modsDirectory);

        var loaderGameVersion = GetLoaderGameVersion(instance.ModLoaderVersion);
        var installPlan = await ResolveModInstallPlanAsync(
            mod.CurseForgeProjectId,
            primaryFileId,
            primaryDirectory,
            modsDirectory,
            instance.MinecraftVersion,
            loaderGameVersion,
            apiKey,
            cancellationToken);

        var dependencyCount = Math.Max(0, installPlan.Count - 1);
        var operation = downloadReporter.StartOperation(
            $"Install {mod.Name}",
            dependencyCount > 0
                ? $"Downloading {mod.Name} and {dependencyCount} required dependencies for {instance.Name}."
                : $"Downloading {file.FileName} for {instance.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var managedFiles = await DownloadInstallPlanAsync(installPlan, apiKey, operationId, cancellationToken);

            if (managedFiles.Count > 0)
            {
                await MergeManagedFilesSnapshotAsync(gameDirectory, managedFiles, cancellationToken);
            }

            downloadReporter.CompleteOperation(
                operationId,
                dependencyCount > 0
                    ? $"{mod.Name} and {dependencyCount} dependencies installed into {instance.Name}."
                    : $"{mod.Name} installed into {instance.Name}.");
            return new ContentInstallResult(dependencyCount);
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Install of {mod.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task<int> CountInstallDependenciesAsync(
        MinecraftInstance instance,
        ContentMod mod,
        ContentModFile file,
        InstanceContentCategory category = InstanceContentCategory.Mods,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new InvalidOperationException("The instance game directory is missing.");
        }

        if (mod.CurseForgeProjectId <= 0 || !int.TryParse(file.Id, out var primaryFileId) || primaryFileId <= 0)
        {
            throw new InvalidOperationException("The selected CurseForge file is invalid.");
        }

        var apiKey = GetApiKey();
        var gameDirectory = Path.GetFullPath(instance.GameDirectory);
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        var primaryDirectory = category switch
        {
            InstanceContentCategory.ResourcePacks => Path.Combine(gameDirectory, "resourcepacks"),
            InstanceContentCategory.ShaderPacks => Path.Combine(gameDirectory, "shaderpacks"),
            _ => modsDirectory
        };
        var loaderGameVersion = GetLoaderGameVersion(instance.ModLoaderVersion);
        var installPlan = await ResolveModInstallPlanAsync(
            mod.CurseForgeProjectId,
            primaryFileId,
            primaryDirectory,
            modsDirectory,
            instance.MinecraftVersion,
            loaderGameVersion,
            apiKey,
            cancellationToken);

        return Math.Max(0, installPlan.Count - 1);
    }

    public async Task<MinecraftInstance> InstallModpackAsync(
        Modpack modpack,
        ModpackInstallOptions options,
        CancellationToken cancellationToken = default)
    {
        if (modpack.CurseForgeProjectId <= 0)
        {
            throw new InvalidOperationException("Selected modpack is missing its CurseForge project id.");
        }

        var apiKey = GetApiKey();
        var operation = downloadReporter.StartOperation(
            $"Install {modpack.Name}",
            $"Preparing CurseForge modpack {modpack.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var fileId = options.CurseForgeFileId > 0
                ? options.CurseForgeFileId
                : throw new InvalidOperationException("Choose a CurseForge modpack version.");

            var archivePath = await DownloadModpackArchiveAsync(
                modpack,
                fileId,
                apiKey,
                operationId,
                cancellationToken);

            var configuredDirectory = options.Configuration.GameDirectory.Trim();
            var installRoot = string.IsNullOrWhiteSpace(configuredDirectory)
                ? Path.Combine(
                    appDataPaths.InstancesDirectory,
                    $"cf-{modpack.CurseForgeProjectId}-{fileId}-{Guid.NewGuid():N}")
                : Path.GetFullPath(configuredDirectory);
            if (Directory.Exists(installRoot) && Directory.EnumerateFileSystemEntries(installRoot).Any())
            {
                throw new InvalidOperationException("The selected game directory must be empty.");
            }

            Directory.CreateDirectory(installRoot);
            var manifest = await ExtractOverridesAndReadManifestAsync(archivePath, installRoot, cancellationToken);
            await WriteManifestSnapshotAsync(installRoot, manifest, cancellationToken);
            var modsDirectory = Path.Combine(installRoot, "mods");
            Directory.CreateDirectory(modsDirectory);

            var requiredFiles = manifest.Files
                .Where(file => file.Required)
                .ToList();

            var managedFiles = await DownloadManifestFilesAsync(
                requiredFiles,
                modsDirectory,
                apiKey,
                operationId,
                cancellationToken);
            await WriteManagedFilesSnapshotAsync(installRoot, managedFiles, cancellationToken);

            var minecraftVersion = string.IsNullOrWhiteSpace(manifest.Minecraft.Version)
                ? modpack.MinecraftVersion
                : manifest.Minecraft.Version;
            var modLoaderVersion = manifest.Minecraft.ModLoaders
                .FirstOrDefault(loader => loader.Primary)?.Id
                ?? manifest.Minecraft.ModLoaders.FirstOrDefault()?.Id;

            var configuration = new MinecraftInstanceConfiguration
            {
                Name = options.Configuration.Name,
                MinecraftVersion = minecraftVersion,
                GameDirectory = installRoot,
                MinimumRamMb = options.Configuration.MinimumRamMb,
                MaximumRamMb = options.Configuration.MaximumRamMb,
                JavaExecutablePath = options.Configuration.JavaExecutablePath,
                JvmArguments = options.Configuration.JvmArguments,
                ScreenWidth = options.Configuration.ScreenWidth,
                ScreenHeight = options.Configuration.ScreenHeight
            };
            var instance = await instanceService.CreateCurseForgeInstanceAsync(
                configuration,
                modLoaderVersion,
                modpack.CurseForgeProjectId,
                fileId,
                modpack.Slug,
                manifest.Name,
                requiredFiles.Count,
                modpack.IconUrl,
                cancellationToken);
            instance = await PersistCachedIconAsync(instance, modpack.IconUrl, cancellationToken);

            downloadReporter.CompleteOperation(operationId, $"{instance.Name} installed.");
            return instance;
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Installation of {modpack.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task<IReadOnlyList<ModpackFileVersion>> GetModpackFilesAsync(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (projectId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(projectId), "CurseForge project id must be positive.");
        }

        var apiKey = GetApiKey();
        var files = await GetProjectFilesAsync(projectId, apiKey, cancellationToken);
        return files
            .OrderByDescending(file => file.FileDate)
            .ThenByDescending(file => file.Id)
            .Select(MapModpackFileVersion)
            .ToList();
    }

    public async Task<string?> GetProjectIconUrlAsync(int projectId, CancellationToken cancellationToken = default)
    {
        var mod = await GetProjectAsync(projectId, cancellationToken);
        var logo = mod?.Logo;
        return string.IsNullOrWhiteSpace(logo?.ThumbnailUrl) ? logo?.Url : logo.ThumbnailUrl;
    }

    public async Task<string?> GetProjectDescriptionHtmlAsync(int projectId, CancellationToken cancellationToken = default)
    {
        if (projectId <= 0)
        {
            return null;
        }

        try
        {
            var apiKey = GetApiKey();
            using var request = CreateRequest(
                HttpMethod.Get,
                new Uri($"{BaseUrl}/v1/mods/{projectId}/description"),
                apiKey);
            using var response = await SendMarketplaceAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var payload = await ReadApiResponseAsync<CurseForgeDataResponse<string>>(response, cancellationToken);
                if (!string.IsNullOrWhiteSpace(payload.Data))
                {
                    return payload.Data;
                }
            }
        }
        catch
        {
            // Fall through to summary from the mod endpoint.
        }

        var mod = await GetProjectAsync(projectId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(mod?.Summary))
        {
            return $"<p>{System.Net.WebUtility.HtmlEncode(mod.Summary)}</p>";
        }

        return null;
    }

    public async Task<string?> GetFileChangelogHtmlAsync(
        int projectId,
        int fileId,
        CancellationToken cancellationToken = default)
    {
        if (projectId <= 0 || fileId <= 0)
        {
            return null;
        }

        try
        {
            var apiKey = GetApiKey();
            using var request = CreateRequest(
                HttpMethod.Get,
                new Uri($"{BaseUrl}/v1/mods/{projectId}/files/{fileId}/changelog"),
                apiKey);
            using var response = await SendMarketplaceAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var payload = await ReadApiResponseAsync<CurseForgeDataResponse<string>>(response, cancellationToken);
            return string.IsNullOrWhiteSpace(payload.Data) ? null : payload.Data;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> GetProjectWebsiteUrlAsync(int projectId, CancellationToken cancellationToken = default)
    {
        var mod = await GetProjectAsync(projectId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(mod?.Links?.WebsiteUrl))
        {
            return mod.Links.WebsiteUrl;
        }

        if (!string.IsNullOrWhiteSpace(mod?.Slug))
        {
            return $"https://www.curseforge.com/minecraft/modpacks/{mod.Slug}";
        }

        return null;
    }

    private async Task<CurseForgeMod?> GetProjectAsync(int projectId, CancellationToken cancellationToken)
    {
        if (projectId <= 0)
        {
            return null;
        }

        var apiKey = GetApiKey();
        using var request = CreateRequest(HttpMethod.Get, new Uri($"{BaseUrl}/v1/mods/{projectId}"), apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeDataResponse<CurseForgeMod>>(response, cancellationToken);
        return payload.Data;
    }

    public async Task<PackUpdatePreview?> GetUpdatePreviewAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type != InstanceType.CurseForge || instance.CurseForgeProjectId <= 0)
        {
            return null;
        }

        var apiKey = GetApiKey();
        var latestFile = await GetLatestCompatibleFileAsync(
            instance.CurseForgeProjectId,
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            apiKey,
            cancellationToken);
        if (latestFile is null || latestFile.Id <= 0 || latestFile.Id == instance.CurseForgeFileId)
        {
            return null;
        }

        var targetLabel = !string.IsNullOrWhiteSpace(latestFile.DisplayName)
            ? latestFile.DisplayName.Trim()
            : !string.IsNullOrWhiteSpace(latestFile.FileName)
                ? latestFile.FileName.Trim()
                : $"CurseForge file {latestFile.Id}";
        var changelog = await GetFileChangelogHtmlAsync(
            instance.CurseForgeProjectId,
            latestFile.Id,
            cancellationToken);

        return new PackUpdatePreview(instance.Name, targetLabel, changelog);
    }

    public async Task<MinecraftInstance> CheckForUpdatesAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type != InstanceType.CurseForge || instance.CurseForgeProjectId <= 0)
        {
            throw new InvalidOperationException($"{instance.Name} is not a CurseForge instance with persisted project metadata.");
        }

        var apiKey = GetApiKey();
        var latestFile = await GetLatestCompatibleFileAsync(
            instance.CurseForgeProjectId,
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            apiKey,
            cancellationToken);
        var hasUpdate = latestFile is not null
                        && latestFile.Id > 0
                        && latestFile.Id != instance.CurseForgeFileId;

        return await instanceService.SetInstanceUpdateStateAsync(instance.Id, hasUpdate, cancellationToken);
    }

    public async Task<MinecraftInstance> InstallUpdateAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type != InstanceType.CurseForge
            || instance.CurseForgeProjectId <= 0
            || string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new InvalidOperationException($"{instance.Name} is not an updateable CurseForge instance.");
        }

        var apiKey = GetApiKey();
        var latestFile = await GetLatestCompatibleFileAsync(
            instance.CurseForgeProjectId,
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            apiKey,
            cancellationToken);
        if (latestFile is null || latestFile.Id <= 0)
        {
            throw new InvalidOperationException(
                $"CurseForge project {instance.CurseForgeProjectId} does not have a compatible update for Minecraft {instance.MinecraftVersion}.");
        }

        if (latestFile.Id == instance.CurseForgeFileId)
        {
            return await instanceService.SetInstanceUpdateStateAsync(instance.Id, false, cancellationToken);
        }

        return await InstallModpackFileAsync(instance, latestFile.Id, cancellationToken);
    }

    public async Task<MinecraftInstance> InstallModpackFileAsync(
        MinecraftInstance instance,
        int fileId,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type != InstanceType.CurseForge
            || instance.CurseForgeProjectId <= 0
            || string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new InvalidOperationException($"{instance.Name} is not an updateable CurseForge instance.");
        }

        if (fileId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fileId), "CurseForge file id must be positive.");
        }

        if (fileId == instance.CurseForgeFileId)
        {
            return await instanceService.SetInstanceUpdateStateAsync(instance.Id, false, cancellationToken);
        }

        var apiKey = GetApiKey();
        var operation = downloadReporter.StartOperation(
            $"Update {instance.Name}",
            $"Installing CurseForge file {fileId} for {instance.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            Directory.CreateDirectory(instance.GameDirectory);
            var previousManagedFiles = await ReadManagedFilesSnapshotAsync(instance.GameDirectory, cancellationToken);
            var backupDirectory = await CreateUpdateBackupAsync(instance.GameDirectory, cancellationToken);
            downloadReporter.ReportTaskProgress(
                operationId,
                "Backup",
                0,
                0,
                $"Snapshot saved to {backupDirectory}.");

            var archivePath = await DownloadModpackArchiveAsync(
                instance.CurseForgeProjectId,
                fileId,
                apiKey,
                operationId,
                cancellationToken);
            var manifest = await ExtractOverridesAndReadManifestAsync(
                archivePath,
                instance.GameDirectory,
                cancellationToken);
            await WriteManifestSnapshotAsync(instance.GameDirectory, manifest, cancellationToken);

            var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
            Directory.CreateDirectory(modsDirectory);
            var requiredFiles = manifest.Files
                .Where(file => file.Required)
                .ToList();
            previousManagedFiles ??= await RecoverManagedFilesFromFingerprintsAsync(
                modsDirectory,
                requiredFiles,
                apiKey,
                operationId,
                cancellationToken);

            // Download the full next set first. Never delete old managed jars until the new
            // downloads succeed — otherwise a failed update leaves the pack missing mods.
            var managedFiles = await DownloadManifestFilesAsync(
                requiredFiles,
                modsDirectory,
                apiKey,
                operationId,
                cancellationToken,
                previousManagedFiles);
            await WriteManagedFilesSnapshotAsync(instance.GameDirectory, managedFiles, cancellationToken);
            await Task.Run(
                () => PruneManagedModFiles(
                    instance.GameDirectory,
                    previousManagedFiles,
                    managedFiles,
                    cancellationToken),
                cancellationToken);

            var minecraftVersion = string.IsNullOrWhiteSpace(manifest.Minecraft.Version)
                ? instance.MinecraftVersion
                : manifest.Minecraft.Version;
            var modLoaderVersion = manifest.Minecraft.ModLoaders
                .FirstOrDefault(loader => loader.Primary)?.Id
                ?? manifest.Minecraft.ModLoaders.FirstOrDefault()?.Id
                ?? instance.ModLoaderVersion;

            var latestCompatible = await GetLatestCompatibleFileAsync(
                instance.CurseForgeProjectId,
                minecraftVersion,
                modLoaderVersion,
                apiKey,
                cancellationToken);
            var hasUpdate = latestCompatible is not null
                            && latestCompatible.Id > 0
                            && latestCompatible.Id != fileId;

            var updated = await instanceService.UpdateCurseForgeMetadataAsync(
                instance.Id,
                fileId,
                manifest.Name,
                requiredFiles.Count,
                minecraftVersion,
                modLoaderVersion,
                hasUpdate,
                cancellationToken);

            downloadReporter.CompleteOperation(operationId, $"{updated.Name} updated to CurseForge file {fileId}.");
            return updated;
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Update of {instance.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task<MinecraftInstance> RepairInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type != InstanceType.CurseForge
            || instance.CurseForgeProjectId <= 0
            || instance.CurseForgeFileId <= 0
            || string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new InvalidOperationException($"{instance.Name} is not a repairable CurseForge instance.");
        }

        var apiKey = GetApiKey();
        var operation = downloadReporter.StartOperation(
            $"Repair {instance.Name}",
            $"Repairing CurseForge instance {instance.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            Directory.CreateDirectory(instance.GameDirectory);
            var previousManagedFiles = await ReadManagedFilesSnapshotAsync(instance.GameDirectory, cancellationToken);
            var archivePath = await DownloadModpackArchiveAsync(
                instance.CurseForgeProjectId,
                instance.CurseForgeFileId,
                apiKey,
                operationId,
                cancellationToken);
            var manifest = await ExtractOverridesAndReadManifestAsync(
                archivePath,
                instance.GameDirectory,
                cancellationToken);
            await WriteManifestSnapshotAsync(instance.GameDirectory, manifest, cancellationToken);

            var modsDirectory = Path.Combine(instance.GameDirectory, "mods");
            Directory.CreateDirectory(modsDirectory);
            var requiredFiles = manifest.Files
                .Where(file => file.Required)
                .ToList();
            previousManagedFiles ??= await RecoverManagedFilesFromFingerprintsAsync(
                modsDirectory,
                requiredFiles,
                apiKey,
                operationId,
                cancellationToken);

            var managedFiles = await DownloadManifestFilesAsync(
                requiredFiles,
                modsDirectory,
                apiKey,
                operationId,
                cancellationToken,
                previousManagedFiles);
            await WriteManagedFilesSnapshotAsync(instance.GameDirectory, managedFiles, cancellationToken);
            await Task.Run(
                () => PruneManagedModFiles(
                    instance.GameDirectory,
                    previousManagedFiles,
                    managedFiles,
                    cancellationToken),
                cancellationToken);

            downloadReporter.CompleteOperation(operationId, $"{instance.Name} repaired.");
            return instance;
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Repair of {instance.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task<IReadOnlyList<ContentUpdateInfo>> CheckContentUpdatesAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            return [];
        }

        var managed = await ReadManagedFilesSnapshotAsync(instance.GameDirectory, cancellationToken);
        if (managed is null || managed.Count == 0)
        {
            return [];
        }

        var apiKey = GetApiKey();
        var updates = new List<ContentUpdateInfo>();
        var seenProjects = new HashSet<int>();

        foreach (var entry in managed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.ProjectId <= 0 || !seenProjects.Add(entry.ProjectId))
            {
                continue;
            }

            var latest = await GetLatestCompatibleFileAsync(
                entry.ProjectId,
                instance.MinecraftVersion,
                instance.ModLoaderVersion,
                apiKey,
                cancellationToken);
            if (latest is null || latest.Id <= 0)
            {
                continue;
            }

            var hasUpdate = latest.Id != entry.FileId;
            string name;
            try
            {
                using var request = CreateRequest(
                    HttpMethod.Get,
                    new Uri($"{BaseUrl}/v1/mods/{entry.ProjectId}"),
                    apiKey);
                using var response = await SendMarketplaceAsync(request, cancellationToken);
                var payload = await ReadApiResponseAsync<CurseForgeDataResponse<CurseForgeMod>>(response, cancellationToken);
                name = string.IsNullOrWhiteSpace(payload.Data?.Name) ? entry.FileName : payload.Data!.Name;
            }
            catch
            {
                name = string.IsNullOrWhiteSpace(entry.FileName) ? $"Project {entry.ProjectId}" : entry.FileName;
            }

            updates.Add(new ContentUpdateInfo
            {
                Id = $"cf:{entry.ProjectId}",
                Provider = "CurseForge",
                ProjectId = entry.ProjectId.ToString(),
                Name = name,
                FileName = entry.FileName,
                CurrentFileId = entry.FileId.ToString(),
                LatestFileId = latest.Id.ToString(),
                LatestDisplayName = latest.DisplayName,
                HasUpdate = hasUpdate,
                Category = GuessContentCategory(entry.FileName)
            });
        }

        return updates
            .OrderByDescending(item => item.HasUpdate)
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task InstallContentUpdatesAsync(
        MinecraftInstance instance,
        IReadOnlyList<string> selectedIds,
        CancellationToken cancellationToken = default)
    {
        if (selectedIds.Count == 0 || string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            return;
        }

        var updates = await CheckContentUpdatesAsync(instance, cancellationToken);
        var selected = updates
            .Where(item => item.HasUpdate && selectedIds.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (selected.Count == 0)
        {
            return;
        }

        var apiKey = GetApiKey();
        foreach (var item in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!int.TryParse(item.ProjectId, out var projectId)
                || !int.TryParse(item.LatestFileId, out var fileId)
                || projectId <= 0
                || fileId <= 0)
            {
                continue;
            }

            // Remove previous managed jar when the file name changes.
            if (!string.IsNullOrWhiteSpace(item.FileName))
            {
                var category = item.Category;
                var folder = category switch
                {
                    InstanceContentCategory.ResourcePacks => "resourcepacks",
                    InstanceContentCategory.ShaderPacks => "shaderpacks",
                    _ => "mods"
                };
                var previousPath = Path.Combine(instance.GameDirectory, folder, item.FileName);
                try
                {
                    if (File.Exists(previousPath))
                    {
                        File.Delete(previousPath);
                    }
                }
                catch
                {
                    // Best-effort prune of the old file.
                }
            }

            var mod = new ContentMod(
                item.ProjectId,
                item.Name,
                "CurseForge",
                string.Empty,
                "CurseForge",
                0,
                null)
            {
                CurseForgeProjectId = projectId
            };
            var file = new ContentModFile(
                fileId.ToString(),
                item.LatestDisplayName,
                item.LatestDisplayName,
                string.Empty,
                DateTimeOffset.UtcNow,
                instance.MinecraftVersion);
            await InstallModAsync(instance, mod, file, item.Category, cancellationToken);
            _ = apiKey;
        }
    }

    private static InstanceContentCategory GuessContentCategory(string fileName)
    {
        var name = fileName ?? string.Empty;
        if (name.Contains("resourcepack", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            // Packs can be mods or RP; default managed CF snapshot entries are mods/.
        }

        return InstanceContentCategory.Mods;
    }

    public async Task<IReadOnlyList<MinecraftModLoaderIndex>> GetMinecraftModLoadersAsync(
        string minecraftVersion,
        bool includeAll,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(minecraftVersion))
        {
            throw new ArgumentException("Minecraft version is required.", nameof(minecraftVersion));
        }

        var apiKey = GetApiKey();
        var uri = BuildUri("/v1/minecraft/modloader", new Dictionary<string, string?>
        {
            ["version"] = minecraftVersion.Trim(),
            ["includeAll"] = includeAll ? "true" : "false"
        });

        using var request = CreateRequest(HttpMethod.Get, uri, apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeMinecraftModLoaderIndex>>(response, cancellationToken);

        return payload.Data
            .Select(loader => new MinecraftModLoaderIndex(
                loader.Name,
                loader.GameVersion,
                (MinecraftModLoaderType)loader.Type,
                loader.Latest,
                loader.Recommended))
            .ToList();
    }

    public async Task<MinecraftModLoader?> GetMinecraftModLoaderAsync(
        string modLoaderName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(modLoaderName))
        {
            throw new ArgumentException("Mod loader name is required.", nameof(modLoaderName));
        }

        var apiKey = GetApiKey();
        using var request = CreateRequest(
            HttpMethod.Get,
            new Uri($"{BaseUrl}/v1/minecraft/modloader/{Uri.EscapeDataString(modLoaderName.Trim())}"),
            apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        var payload = await ReadApiResponseAsync<CurseForgeDataResponse<CurseForgeMinecraftModLoader>>(response, cancellationToken);
        var loader = payload.Data;
        if (loader is null)
        {
            return null;
        }

        return new MinecraftModLoader(
            loader.Name,
            (MinecraftModLoaderType)loader.Type,
            (MinecraftModLoaderInstallMethod)loader.InstallMethod,
            loader.MinecraftVersion,
            loader.DownloadUrl,
            loader.FileName,
            loader.MavenVersionString,
            loader.VersionJson,
            loader.AdditionalFilesJson,
            loader.InstallProfileJson);
    }

    private async Task<int> GetLatestFileIdAsync(
        int projectId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var files = await GetProjectFilesAsync(projectId, apiKey, cancellationToken, pageSize: 1, maxFiles: 1);
        var fileId = files.FirstOrDefault()?.Id ?? 0;

        return fileId <= 0
            ? throw new InvalidOperationException($"CurseForge project {projectId} has no downloadable files.")
            : fileId;
    }

    private async Task<CurseForgeFile?> GetLatestCompatibleFileAsync(
        int projectId,
        string minecraftVersion,
        string? modLoaderVersion,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var files = await GetProjectFilesAsync(projectId, apiKey, cancellationToken);
        var loaderGameVersion = GetLoaderGameVersion(modLoaderVersion);
        var channel = await ResolvePackUpdateChannelAsync(cancellationToken);

        // Prefer client/main pack files. Server packs share game versions and would
        // "update" an instance into the wrong archive (missing/wrong mods).
        var compatible = files
            .Where(file => !IsServerPackFile(file))
            .Where(file => IsCompatibleFile(file, minecraftVersion, loaderGameVersion))
            .ToList();

        return SelectByUpdateChannel(compatible, channel);
    }

    private async Task<PackUpdateChannel> ResolvePackUpdateChannelAsync(CancellationToken cancellationToken)
    {
        try
        {
            var settings = await settingsService.LoadAsync(cancellationToken);
            return settings.PackUpdateChannel;
        }
        catch
        {
            return PackUpdateChannel.Release;
        }
    }

    private static CurseForgeFile? SelectByUpdateChannel(
        IReadOnlyList<CurseForgeFile> compatible,
        PackUpdateChannel channel)
    {
        static CurseForgeFile? Newest(IEnumerable<CurseForgeFile> files) =>
            files
                .OrderByDescending(file => file.FileDate)
                .ThenByDescending(file => file.Id)
                .FirstOrDefault();

        if (channel == PackUpdateChannel.Release)
        {
            var release = Newest(compatible.Where(file => file.ReleaseType == CurseForgeFileReleaseTypeRelease));
            // Fall back to any compatible non-server file if no Release-tagged pack exists.
            return release ?? Newest(compatible);
        }

        var maxReleaseType = channel == PackUpdateChannel.Alpha ? 3 : 2;
        return Newest(compatible.Where(file => file.ReleaseType > 0 && file.ReleaseType <= maxReleaseType))
               ?? Newest(compatible);
    }

    private static bool IsServerPackFile(CurseForgeFile file)
    {
        if (file.IsServerPack)
        {
            return true;
        }

        var name = $"{file.DisplayName} {file.FileName}";
        return name.Contains("server pack", StringComparison.OrdinalIgnoreCase)
               || name.Contains("serverpack", StringComparison.OrdinalIgnoreCase)
               || (name.Contains("server", StringComparison.OrdinalIgnoreCase)
                   && name.Contains(".zip", StringComparison.OrdinalIgnoreCase)
                   && !name.Contains("client", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<IReadOnlyList<CurseForgeFile>> GetProjectFilesAsync(
        int projectId,
        string apiKey,
        CancellationToken cancellationToken,
        int pageSize = 50,
        int maxFiles = 200)
    {
        var files = new List<CurseForgeFile>();
        var index = 0;

        while (files.Count < maxFiles)
        {
            var remaining = maxFiles - files.Count;
            var requestPageSize = Math.Min(pageSize, remaining);
            var uri = BuildUri($"/v1/mods/{projectId}/files", new Dictionary<string, string?>
            {
                ["pageSize"] = requestPageSize.ToString(),
                ["index"] = index.ToString()
            });

            using var request = CreateRequest(HttpMethod.Get, uri, apiKey);
            using var response = await SendMarketplaceAsync(request, cancellationToken);
            var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeFile>>(response, cancellationToken);
            if (payload.Data.Count == 0)
            {
                break;
            }

            files.AddRange(payload.Data);
            if (payload.Data.Count < requestPageSize)
            {
                break;
            }

            index += payload.Data.Count;
        }

        return files;
    }

    private static ModpackFileVersion MapModpackFileVersion(CurseForgeFile file)
    {
        var displayName = !string.IsNullOrWhiteSpace(file.DisplayName)
            ? file.DisplayName.Trim()
            : !string.IsNullOrWhiteSpace(file.FileName)
                ? file.FileName.Trim()
                : $"File {file.Id}";
        var minecraftVersions = file.GameVersions
            .Where(version => version.Any(char.IsDigit) && version.Contains('.', StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(version => version, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var minecraftVersionLabel = minecraftVersions.Count == 0
            ? string.Empty
            : string.Join(", ", minecraftVersions.Take(3));

        return new ModpackFileVersion(
            file.Id,
            displayName,
            file.FileName,
            file.FileDate,
            minecraftVersionLabel,
            file.GameVersions);
    }

    private static bool IsCompatibleFile(
        CurseForgeFile file,
        string minecraftVersion,
        string loaderGameVersion)
    {
        var hasMinecraftVersion = file.GameVersions.Any(version =>
            version.Equals(minecraftVersion, StringComparison.OrdinalIgnoreCase));
        if (!hasMinecraftVersion)
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(loaderGameVersion)
               || file.GameVersions.Any(version => version.Equals(loaderGameVersion, StringComparison.OrdinalIgnoreCase));
    }

    private static string GetLoaderGameVersion(string? modLoaderVersion)
    {
        if (string.IsNullOrWhiteSpace(modLoaderVersion))
        {
            return string.Empty;
        }

        var normalized = modLoaderVersion.Trim().ToLowerInvariant();
        if (normalized.Contains("neoforge", StringComparison.Ordinal))
        {
            return "NeoForge";
        }

        if (normalized.Contains("forge", StringComparison.Ordinal))
        {
            return "Forge";
        }

        if (normalized.Contains("fabric", StringComparison.Ordinal))
        {
            return "Fabric";
        }

        if (normalized.Contains("quilt", StringComparison.Ordinal))
        {
            return "Quilt";
        }

        return string.Empty;
    }

    private async Task<IReadOnlyList<CurseForgeInstallTarget>> ResolveModInstallPlanAsync(
        int primaryProjectId,
        int primaryFileId,
        string primaryDirectory,
        string modsDirectory,
        string minecraftVersion,
        string loaderGameVersion,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var installPlan = new List<CurseForgeInstallTarget>();
        var seenFiles = new HashSet<(int ProjectId, int FileId)>();
        var pendingDependencyModIds = new Queue<int>();

        await EnqueueInstallTargetAsync(
            installPlan,
            seenFiles,
            pendingDependencyModIds,
            primaryProjectId,
            primaryFileId,
            primaryDirectory,
            modsDirectory,
            apiKey,
            cancellationToken);

        while (pendingDependencyModIds.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dependencyModId = pendingDependencyModIds.Dequeue();
            if (dependencyModId <= 0)
            {
                continue;
            }

            var compatibleFile = await GetLatestCompatibleFileAsync(
                dependencyModId,
                minecraftVersion,
                loaderGameVersion,
                apiKey,
                cancellationToken);
            if (compatibleFile is null)
            {
                throw new InvalidOperationException(
                    $"Could not find a compatible CurseForge file for required dependency project {dependencyModId}.");
            }

            await EnqueueInstallTargetAsync(
                installPlan,
                seenFiles,
                pendingDependencyModIds,
                dependencyModId,
                compatibleFile.Id,
                modsDirectory,
                modsDirectory,
                apiKey,
                cancellationToken);
        }

        return installPlan;
    }

    private async Task EnqueueInstallTargetAsync(
        List<CurseForgeInstallTarget> installPlan,
        HashSet<(int ProjectId, int FileId)> seenFiles,
        Queue<int> pendingDependencyModIds,
        int projectId,
        int fileId,
        string destinationDirectory,
        string modsDirectory,
        string apiKey,
        CancellationToken cancellationToken)
    {
        if (!seenFiles.Add((projectId, fileId)))
        {
            return;
        }

        var trackInManagedSnapshot = string.Equals(
            Path.GetFullPath(destinationDirectory),
            Path.GetFullPath(modsDirectory),
            StringComparison.OrdinalIgnoreCase);
        installPlan.Add(new CurseForgeInstallTarget(projectId, fileId, destinationDirectory, trackInManagedSnapshot));

        var metadata = await GetFileMetadataAsync(projectId, fileId, apiKey, cancellationToken);
        foreach (var dependency in metadata.Dependencies)
        {
            if (dependency.RelationType != CurseForgeRequiredDependencyRelationType || dependency.ModId <= 0)
            {
                continue;
            }

            pendingDependencyModIds.Enqueue(dependency.ModId);
        }
    }

    private async Task<IReadOnlyList<CurseForgeManagedFile>> DownloadInstallPlanAsync(
        IReadOnlyList<CurseForgeInstallTarget> installPlan,
        string apiKey,
        string operationId,
        CancellationToken cancellationToken)
    {
        if (installPlan.Count == 0)
        {
            return [];
        }

        var completedCount = 0;
        var failures = new List<string>();
        var managedFiles = new List<CurseForgeManagedFile>();
        var failuresGate = new object();
        var metadataByFileId = await GetFilesMetadataAsync(
            installPlan.Select(target => target.FileId),
            apiKey,
            cancellationToken);

        downloadReporter.ReportTaskProgress(
            operationId,
            "Download content",
            0,
            installPlan.Count,
            $"Downloading {installPlan.Count} CurseForge file(s).");

        await Parallel.ForEachAsync(
            installPlan,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxParallelModDownloads,
                CancellationToken = cancellationToken
            },
            async (target, token) =>
            {
                try
                {
                    metadataByFileId.TryGetValue(target.FileId, out var metadata);
                    var managedFile = await DownloadCurseForgeFileAsync(
                        target.ProjectId,
                        target.FileId,
                        target.DestinationDirectory,
                        metadata,
                        apiKey,
                        token);
                    if (target.TrackInManagedSnapshot)
                    {
                        lock (failuresGate)
                        {
                            managedFiles.Add(managedFile);
                        }
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    lock (failuresGate)
                    {
                        failures.Add($"{target.ProjectId}/{target.FileId}: {exception.Message}");
                    }
                }
                finally
                {
                    var completed = Interlocked.Increment(ref completedCount);
                    downloadReporter.ReportTaskProgress(
                        operationId,
                        $"Download content {completed}/{installPlan.Count}",
                        completed,
                        installPlan.Count,
                        $"Downloaded {completed}/{installPlan.Count} CurseForge file(s).");
                }
            });

        if (failures.Count > 0)
        {
            throw new InvalidOperationException(
                $"Failed to download {failures.Count}/{installPlan.Count} CurseForge files. First failure: {failures[0]}");
        }

        return managedFiles
            .OrderBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<string> DownloadModpackArchiveAsync(
        Modpack modpack,
        int fileId,
        string apiKey,
        string operationId,
        CancellationToken cancellationToken)
    {
        return await DownloadModpackArchiveAsync(
            modpack.CurseForgeProjectId,
            fileId,
            apiKey,
            operationId,
            cancellationToken);
    }

    private async Task<string> DownloadModpackArchiveAsync(
        int projectId,
        int fileId,
        string apiKey,
        string operationId,
        CancellationToken cancellationToken)
    {
        var url = await GetDownloadUrlAsync(projectId, fileId, apiKey, cancellationToken);
        var tempDirectory = Path.Combine(Path.GetTempPath(), Constants.ApplicationName, "curseforge");
        Directory.CreateDirectory(tempDirectory);
        var archivePath = Path.Combine(tempDirectory, $"{projectId}-{fileId}.zip");

        await DownloadFileAsync(url, archivePath, operationId, cancellationToken);
        return archivePath;
    }

    private async Task<(CurseForgeManagedFile ManagedFile, bool Skipped)> DownloadManifestFileAsync(
        CurseForgeManifestFile manifestFile,
        string modsDirectory,
        string apiKey,
        CancellationToken cancellationToken,
        CurseForgeManagedFile? existingManagedFile,
        CurseForgeFile? metadata)
    {
        if (await TryReuseExistingManagedFileAsync(
                modsDirectory,
                existingManagedFile,
                manifestFile.ProjectId,
                manifestFile.FileId,
                metadata,
                cancellationToken) is { } reused)
        {
            return (reused, true);
        }

        var downloaded = await DownloadCurseForgeFileAsync(
            manifestFile.ProjectId,
            manifestFile.FileId,
            modsDirectory,
            metadata,
            apiKey,
            cancellationToken);
        return (downloaded, false);
    }

    private static async Task<CurseForgeManagedFile?> TryReuseExistingManagedFileAsync(
        string modsDirectory,
        CurseForgeManagedFile? existingManagedFile,
        int projectId,
        int fileId,
        CurseForgeFile? metadata,
        CancellationToken cancellationToken)
    {
        if (existingManagedFile is null
            || existingManagedFile.ProjectId != projectId
            || existingManagedFile.FileId != fileId
            || string.IsNullOrWhiteSpace(existingManagedFile.FileName))
        {
            return null;
        }

        var destinationPath = Path.Combine(modsDirectory, existingManagedFile.FileName);
        if (!File.Exists(destinationPath))
        {
            return null;
        }

        var actualLength = new FileInfo(destinationPath).Length;
        if (actualLength <= 0)
        {
            return null;
        }

        // Prefer fresh metadata; fall back to what was recorded when the jar was downloaded.
        var expectedLength = metadata?.FileLength > 0 ? metadata.FileLength : existingManagedFile.FileLength;
        var expectedSha1 = GetSha1(metadata) ?? existingManagedFile.Sha1;
        if (expectedLength > 0 && actualLength != expectedLength)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(expectedSha1))
        {
            var actualSha1 = await ComputeSha1Async(destinationPath, cancellationToken);
            if (!actualSha1.Equals(expectedSha1, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return new CurseForgeManagedFile(projectId, fileId, existingManagedFile.FileName)
        {
            FileLength = actualLength,
            Sha1 = expectedSha1
        };
    }

    private async Task<CurseForgeManagedFile> DownloadCurseForgeFileAsync(
        int projectId,
        int fileId,
        string destinationDirectory,
        CurseForgeFile? metadata,
        string apiKey,
        CancellationToken cancellationToken)
    {
        Uri url;
        if (!string.IsNullOrWhiteSpace(metadata?.DownloadUrl)
            && Uri.TryCreate(metadata.DownloadUrl, UriKind.Absolute, out var metadataUrl))
        {
            url = metadataUrl;
        }
        else if (!string.IsNullOrWhiteSpace(metadata?.FileName))
        {
            // Third-party-distribution-blocked files report no downloadUrl, but the CDN path
            // is derivable from the file id and name; this is the same fallback as below.
            url = BuildForgeCdnUri(fileId, metadata.FileName);
        }
        else
        {
            url = await GetDownloadUrlAsync(projectId, fileId, apiKey, cancellationToken);
        }

        var fileName = GetSafeFileNameFromUri(url);
        if (string.IsNullOrWhiteSpace(Path.GetExtension(fileName)))
        {
            fileName = $"{projectId}-{fileId}.jar";
        }

        var expectedLength = metadata?.FileLength ?? 0;
        var expectedSha1 = GetSha1(metadata);
        var destinationPath = Path.Combine(destinationDirectory, fileName);

        const int maxAttempts = 2;
        for (var attempt = 1; ; attempt++)
        {
            var partialPath = $"{destinationPath}.mineportal-part-{Guid.NewGuid():N}";
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();

                long actualLength;
                string actualSha1;
                using (var sha1 = System.Security.Cryptography.IncrementalHash.CreateHash(
                           System.Security.Cryptography.HashAlgorithmName.SHA1))
                {
                    await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
                    await using (var output = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
                    {
                        var buffer = new byte[128 * 1024];
                        int read;
                        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                        {
                            sha1.AppendData(buffer, 0, read);
                            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                        }

                        actualLength = output.Length;
                    }

                    actualSha1 = Convert.ToHexString(sha1.GetHashAndReset());
                }

                var lengthMismatch = expectedLength > 0 && actualLength != expectedLength;
                var hashMismatch = !string.IsNullOrWhiteSpace(expectedSha1)
                                   && !actualSha1.Equals(expectedSha1, StringComparison.OrdinalIgnoreCase);
                if (lengthMismatch || hashMismatch)
                {
                    if (attempt < maxAttempts)
                    {
                        continue;
                    }

                    var check = hashMismatch ? "SHA-1" : "file size";
                    throw new InvalidOperationException(
                        $"Downloaded {fileName} did not match CurseForge's published {check} after {maxAttempts} attempts.");
                }

                File.Move(partialPath, destinationPath, overwrite: true);
                return new CurseForgeManagedFile(projectId, fileId, fileName)
                {
                    FileLength = actualLength,
                    Sha1 = actualSha1
                };
            }
            finally
            {
                File.Delete(partialPath);
            }
        }
    }

    private static string? GetSha1(CurseForgeFile? metadata)
    {
        const int sha1Algo = 1;
        var value = metadata?.Hashes?
            .FirstOrDefault(hash => hash.Algo == sha1Algo && !string.IsNullOrWhiteSpace(hash.Value))?
            .Value
            .Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static async Task<string> ComputeSha1Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true);
        return Convert.ToHexString(await System.Security.Cryptography.SHA1.HashDataAsync(stream, cancellationToken));
    }

    /// <summary>
    /// Fetches metadata (download URL, file name, size, hashes) for many files in one request
    /// instead of one <c>download-url</c> call per file. Best-effort: on any API failure the
    /// missing files fall back to the per-file lookup.
    /// </summary>
    private async Task<IReadOnlyDictionary<int, CurseForgeFile>> GetFilesMetadataAsync(
        IEnumerable<int> fileIds,
        string apiKey,
        CancellationToken cancellationToken)
    {
        const int batchSize = 500;
        var result = new Dictionary<int, CurseForgeFile>();
        var distinctIds = fileIds.Where(id => id > 0).Distinct().ToList();

        foreach (var batch in distinctIds.Chunk(batchSize))
        {
            try
            {
                using var request = CreateRequest(HttpMethod.Post, new Uri($"{BaseUrl}/v1/mods/files"), apiKey);
                request.Content = JsonContent(new { fileIds = batch });
                using var response = await SendMarketplaceAsync(request, cancellationToken);
                var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeFile>>(response, cancellationToken);
                foreach (var file in payload.Data.Where(file => file.Id > 0))
                {
                    result[file.Id] = file;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Per-file fallback handles anything missing.
            }
        }

        return result;
    }

    /// <summary>
    /// Rebuilds a managed-files list for an instance whose snapshot is missing, by fingerprinting
    /// the jars in mods/ and asking CurseForge which files they are. Only jars that belong to a
    /// project in the pack's manifest are claimed, so mods the user added themselves are never
    /// treated as managed (and so are never pruned). Best-effort: returns null on failure.
    /// </summary>
    private async Task<IReadOnlyList<CurseForgeManagedFile>?> RecoverManagedFilesFromFingerprintsAsync(
        string modsDirectory,
        IReadOnlyList<CurseForgeManifestFile> manifestFiles,
        string apiKey,
        string operationId,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(modsDirectory))
        {
            return null;
        }

        var jarPaths = Directory.EnumerateFiles(modsDirectory, "*.jar").ToList();
        if (jarPaths.Count == 0)
        {
            return null;
        }

        try
        {
            downloadReporter.ReportTaskProgress(
                operationId,
                "Identify mods",
                0,
                jarPaths.Count,
                $"No mod list found; identifying {jarPaths.Count} existing jars with CurseForge fingerprints.");

            var pathsByFingerprint = new Dictionary<long, List<string>>();
            var gate = new object();
            await Parallel.ForEachAsync(
                jarPaths,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = Environment.ProcessorCount,
                    CancellationToken = cancellationToken
                },
                async (path, token) =>
                {
                    var fingerprint = await CurseForgeFingerprint.ComputeAsync(path, token);
                    lock (gate)
                    {
                        if (!pathsByFingerprint.TryGetValue(fingerprint, out var paths))
                        {
                            pathsByFingerprint[fingerprint] = paths = [];
                        }

                        paths.Add(path);
                    }
                });

            using var request = CreateRequest(
                HttpMethod.Post,
                new Uri($"{BaseUrl}/v1/fingerprints/{MinecraftGameId}"),
                apiKey);
            request.Content = JsonContent(new { fingerprints = pathsByFingerprint.Keys.ToArray() });
            using var response = await SendMarketplaceAsync(request, cancellationToken);
            var payload = await ReadApiResponseAsync<CurseForgeDataResponse<CurseForgeFingerprintMatches>>(
                response,
                cancellationToken);

            var manifestProjects = manifestFiles.Select(file => file.ProjectId).ToHashSet();
            var recovered = new List<CurseForgeManagedFile>();
            foreach (var match in payload.Data?.ExactMatches ?? [])
            {
                if (match.File is not { Id: > 0 } file)
                {
                    continue;
                }

                var projectId = file.ModId > 0 ? file.ModId : match.Id;
                if (!manifestProjects.Contains(projectId)
                    || !pathsByFingerprint.TryGetValue(file.FileFingerprint, out var paths))
                {
                    continue;
                }

                foreach (var path in paths)
                {
                    recovered.Add(new CurseForgeManagedFile(projectId, file.Id, Path.GetFileName(path))
                    {
                        FileLength = file.FileLength,
                        Sha1 = GetSha1(file)
                    });
                }
            }

            downloadReporter.ReportTaskProgress(
                operationId,
                "Identify mods",
                jarPaths.Count,
                jarPaths.Count,
                $"Identified {recovered.Count}/{jarPaths.Count} existing jars as pack mods.");
            return recovered;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static StringContent JsonContent<T>(T payload) =>
        new(JsonSerializer.Serialize(payload, JsonOptions), System.Text.Encoding.UTF8, "application/json");

    private async Task<IReadOnlyList<CurseForgeManagedFile>> DownloadManifestFilesAsync(
        IReadOnlyList<CurseForgeManifestFile> files,
        string modsDirectory,
        string apiKey,
        string operationId,
        CancellationToken cancellationToken,
        IReadOnlyList<CurseForgeManagedFile>? previousManagedFiles = null)
    {
        var completedCount = 0;
        var skippedCount = 0;
        var failures = new List<string>();
        var managedFiles = new List<CurseForgeManagedFile>();
        var failuresGate = new object();
        var previousByKey = (previousManagedFiles ?? [])
            .GroupBy(file => (file.ProjectId, file.FileId))
            .ToDictionary(group => group.Key, group => group.Last());
        var metadataByFileId = await GetFilesMetadataAsync(
            files.Select(file => file.FileId),
            apiKey,
            cancellationToken);

        downloadReporter.ReportTaskProgress(
            operationId,
            "Download mods",
            0,
            files.Count,
            $"Syncing {files.Count} required CurseForge files (unchanged mods are skipped).");

        await Parallel.ForEachAsync(
            files,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxParallelModDownloads,
                CancellationToken = cancellationToken
            },
            async (file, token) =>
            {
                try
                {
                    previousByKey.TryGetValue((file.ProjectId, file.FileId), out var existing);
                    metadataByFileId.TryGetValue(file.FileId, out var metadata);
                    var (managedFile, skipped) = await DownloadManifestFileAsync(
                        file,
                        modsDirectory,
                        apiKey,
                        token,
                        existing,
                        metadata);
                    lock (failuresGate)
                    {
                        managedFiles.Add(managedFile);
                        if (skipped)
                        {
                            skippedCount++;
                        }
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    lock (failuresGate)
                    {
                        failures.Add($"{file.ProjectId}/{file.FileId}: {exception.Message}");
                    }
                }
                finally
                {
                    var completed = Interlocked.Increment(ref completedCount);
                    downloadReporter.ReportTaskProgress(
                        operationId,
                        $"Download mods {completed}/{files.Count}",
                        completed,
                        files.Count,
                        $"Synced {completed}/{files.Count} required CurseForge files.");
                }
            });

        if (failures.Count > 0)
        {
            throw new InvalidOperationException(
                $"Failed to download {failures.Count}/{files.Count} CurseForge files. First failure: {failures[0]}");
        }

        var downloadedCount = files.Count - skippedCount;
        downloadReporter.ReportTaskProgress(
            operationId,
            "Download mods",
            files.Count,
            files.Count,
            $"Synced {files.Count} CurseForge files ({downloadedCount} downloaded, {skippedCount} unchanged).");

        return managedFiles
            .OrderBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<Uri> GetDownloadUrlAsync(
        int projectId,
        int fileId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(
            HttpMethod.Get,
            new Uri($"{BaseUrl}/v1/mods/{projectId}/files/{fileId}/download-url"),
            apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var payload = await ReadApiResponseAsync<CurseForgeDataResponse<string>>(response, cancellationToken);

            if (!string.IsNullOrWhiteSpace(payload.Data))
            {
                return new Uri(payload.Data);
            }
        }
        else if (response.StatusCode != HttpStatusCode.Forbidden)
        {
            await ReadApiResponseAsync<CurseForgeDataResponse<string>>(response, cancellationToken);
        }

        return await GetMetadataDownloadUrlAsync(projectId, fileId, apiKey, cancellationToken);
    }

    private async Task<Uri> GetMetadataDownloadUrlAsync(
        int projectId,
        int fileId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var file = await GetFileMetadataAsync(projectId, fileId, apiKey, cancellationToken);

        if (!string.IsNullOrWhiteSpace(file.DownloadUrl))
        {
            return new Uri(file.DownloadUrl);
        }

        if (!string.IsNullOrWhiteSpace(file.FileName))
        {
            return BuildForgeCdnUri(fileId, file.FileName);
        }

        var websiteUrl = await GetProjectWebsiteUrlAsync(projectId, apiKey, cancellationToken);
        var manualDownloadUrl = new Uri($"{websiteUrl.ToString().TrimEnd('/')}/download/{fileId}");

        throw new InvalidOperationException(
            $"CurseForge file {projectId}/{fileId} is blocked by the API and file metadata did not expose a usable filename or download URL. Manual download: {manualDownloadUrl}");
    }

    private async Task<CurseForgeFile> GetFileMetadataAsync(
        int projectId,
        int fileId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, new Uri($"{BaseUrl}/v1/mods/{projectId}/files/{fileId}"), apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeDataResponse<CurseForgeFile>>(response, cancellationToken);

        return payload.Data
               ?? throw new InvalidOperationException($"CurseForge file metadata was empty for {projectId}/{fileId}.");
    }

    private async Task<Uri> GetProjectWebsiteUrlAsync(
        int projectId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, new Uri($"{BaseUrl}/v1/mods/{projectId}"), apiKey);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        var payload = await ReadApiResponseAsync<CurseForgeDataResponse<CurseForgeMod>>(response, cancellationToken);
        var websiteUrl = payload.Data?.Links?.WebsiteUrl;

        if (!string.IsNullOrWhiteSpace(websiteUrl) && Uri.TryCreate(websiteUrl, UriKind.Absolute, out var parsedUri))
        {
            return parsedUri;
        }

        if (!string.IsNullOrWhiteSpace(payload.Data?.Slug))
        {
            return new Uri($"https://www.curseforge.com/minecraft/mc-mods/{payload.Data.Slug}");
        }

        throw new InvalidOperationException($"CurseForge project {projectId} does not expose a website URL.");
    }

    private async Task DownloadFileAsync(
        Uri source,
        string destinationPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        var partialPath = $"{destinationPath}.mineportal-part-{Guid.NewGuid():N}";

        try
        {
            using var response = await httpClient.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? 0;
            var downloadedBytes = 0L;

            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
            {
                var buffer = new byte[128 * 1024];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    downloadedBytes += read;
                    downloadReporter.ReportByteProgress(operationId, downloadedBytes, totalBytes);
                }
            }

            File.Move(partialPath, destinationPath, overwrite: true);
        }
        finally
        {
            File.Delete(partialPath);
        }
    }

    // Zip extraction is synchronous: run it off the caller's (often the UI) thread.
    private static Task<CurseForgeManifest> ExtractOverridesAndReadManifestAsync(
        string archivePath,
        string installRoot,
        CancellationToken cancellationToken) =>
        Task.Run(() => ExtractOverridesAndReadManifestCoreAsync(archivePath, installRoot, cancellationToken), cancellationToken);

    private static async Task<CurseForgeManifest> ExtractOverridesAndReadManifestCoreAsync(
        string archivePath,
        string installRoot,
        CancellationToken cancellationToken)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        var manifestEntry = archive.GetEntry("manifest.json")
                            ?? throw new InvalidOperationException("CurseForge modpack archive does not contain manifest.json.");

        await using var manifestStream = manifestEntry.Open();
        var manifest = await JsonSerializer.DeserializeAsync<CurseForgeManifest>(manifestStream, JsonOptions, cancellationToken)
                       ?? throw new InvalidOperationException("CurseForge modpack manifest could not be parsed.");

        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!entry.FullName.StartsWith("overrides/", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(entry.Name))
            {
                continue;
            }

            var relativePath = entry.FullName["overrides/".Length..];
            var destinationPath = Path.GetFullPath(Path.Combine(installRoot, relativePath));
            var installRootFullPath = Path.GetFullPath(installRoot);

            if (!destinationPath.StartsWith(installRootFullPath, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("CurseForge archive contains an unsafe override path.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            entry.ExtractToFile(destinationPath, overwrite: true);
        }

        return manifest;
    }

    private static async Task<CurseForgeManifest?> ReadManifestSnapshotAsync(
        string instanceDirectory,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(instanceDirectory, ManifestSnapshotFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return await JsonSerializer.DeserializeAsync<CurseForgeManifest>(stream, JsonOptions, cancellationToken);
    }

    private static async Task WriteManifestSnapshotAsync(
        string instanceDirectory,
        CurseForgeManifest manifest,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(instanceDirectory);
        var path = Path.Combine(instanceDirectory, ManifestSnapshotFileName);
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await JsonSerializer.SerializeAsync(stream, manifest, JsonOptions, cancellationToken);
    }

    private static async Task<IReadOnlyList<CurseForgeManagedFile>?> ReadManagedFilesSnapshotAsync(
        string instanceDirectory,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(instanceDirectory, ManagedFilesSnapshotFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return await JsonSerializer.DeserializeAsync<List<CurseForgeManagedFile>>(stream, JsonOptions, cancellationToken);
    }

    private static void PruneManagedModFiles(
        string instanceDirectory,
        IReadOnlyList<CurseForgeManagedFile>? previousManagedFiles,
        IReadOnlyList<CurseForgeManagedFile> nextManagedFiles,
        CancellationToken cancellationToken)
    {
        var previousPaths = previousManagedFiles?
            .Select(file => ToManagedModRelativePath(file.FileName))
            .ToList();
        var nextPaths = nextManagedFiles
            .Select(file => ToManagedModRelativePath(file.FileName))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        InstanceManagedFilesPruner.PruneRemovedSnapshotFiles(
            instanceDirectory,
            previousPaths,
            nextPaths,
            cancellationToken);
    }

    private static string ToManagedModRelativePath(string fileName) =>
        InstanceManagedFilesPruner.NormalizeRelativePath(Path.Combine("mods", fileName));

    private static async Task WriteManagedFilesSnapshotAsync(
        string instanceDirectory,
        IReadOnlyList<CurseForgeManagedFile> files,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(instanceDirectory);
        var path = Path.Combine(instanceDirectory, ManagedFilesSnapshotFileName);
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await JsonSerializer.SerializeAsync(stream, files, JsonOptions, cancellationToken);
    }

    private static async Task MergeManagedFilesSnapshotAsync(
        string instanceDirectory,
        IReadOnlyList<CurseForgeManagedFile> newFiles,
        CancellationToken cancellationToken)
    {
        if (newFiles.Count == 0)
        {
            return;
        }

        var existingFiles = await ReadManagedFilesSnapshotAsync(instanceDirectory, cancellationToken) ?? [];
        var mergedFiles = existingFiles.ToDictionary(file => (file.ProjectId, file.FileId));
        foreach (var newFile in newFiles)
        {
            mergedFiles[(newFile.ProjectId, newFile.FileId)] = newFile;
        }

        await WriteManagedFilesSnapshotAsync(
            instanceDirectory,
            mergedFiles.Values
                .OrderBy(file => file.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            cancellationToken);
    }

    // Copies the whole mods/config tree: run it off the caller's (often the UI) thread.
    private static Task<string> CreateUpdateBackupAsync(
        string instanceDirectory,
        CancellationToken cancellationToken) =>
        Task.Run(() => CreateUpdateBackup(instanceDirectory, cancellationToken), cancellationToken);

    private static string CreateUpdateBackup(
        string instanceDirectory,
        CancellationToken cancellationToken)
    {
        var backupsDirectory = Path.Combine(instanceDirectory, "backups");
        var backupDirectory = Path.Combine(
            backupsDirectory,
            $"mineportal-update-{DateTimeOffset.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(backupDirectory);

        foreach (var directoryName in new[] { "mods", "config", "defaultconfigs", "kubejs", "scripts", "resourcepacks", "shaderpacks" })
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceDirectory = Path.Combine(instanceDirectory, directoryName);
            if (Directory.Exists(sourceDirectory))
            {
                CopyDirectory(sourceDirectory, Path.Combine(backupDirectory, directoryName), cancellationToken);
            }
        }

        foreach (var fileName in new[] { ManifestSnapshotFileName, ManagedFilesSnapshotFileName, "options.txt" })
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourcePath = Path.Combine(instanceDirectory, fileName);
            if (File.Exists(sourcePath))
            {
                File.Copy(sourcePath, Path.Combine(backupDirectory, fileName), overwrite: true);
            }
        }

        return backupDirectory;
    }

    private static void CopyDirectory(
        string sourceDirectory,
        string destinationDirectory,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var sourceFile in Directory.EnumerateFiles(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();

            File.Copy(
                sourceFile,
                Path.Combine(destinationDirectory, Path.GetFileName(sourceFile)),
                overwrite: true);
        }

        foreach (var sourceChildDirectory in Directory.EnumerateDirectories(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();

            CopyDirectory(
                sourceChildDirectory,
                Path.Combine(destinationDirectory, Path.GetFileName(sourceChildDirectory)),
                cancellationToken);
        }
    }

    private static bool IsPathInside(string candidatePath, string directoryPath)
    {
        var normalizedCandidate = Path.GetFullPath(candidatePath);
        var normalizedDirectory = Path.GetFullPath(directoryPath);
        if (!normalizedDirectory.EndsWith(Path.DirectorySeparatorChar))
        {
            normalizedDirectory += Path.DirectorySeparatorChar;
        }

        return normalizedCandidate.StartsWith(normalizedDirectory, StringComparison.Ordinal);
    }

    private static ContentMod MapContentMod(CurseForgeMod mod)
    {
        var author = mod.Authors.FirstOrDefault()?.Name ?? "Unknown author";
        return new ContentMod(
            mod.Id.ToString(),
            mod.Name,
            author,
            mod.Summary,
            "CurseForge",
            mod.DownloadCount,
            mod.Logo?.ThumbnailUrl ?? mod.Logo?.Url)
        {
            CurseForgeProjectId = mod.Id,
            Slug = mod.Slug ?? string.Empty
        };
    }

    private static ContentModFile MapContentModFile(CurseForgeFile file)
    {
        var gameVersions = file.GameVersions ?? [];
        return new ContentModFile(
            file.Id.ToString(),
            string.IsNullOrWhiteSpace(file.DisplayName) ? file.FileName : file.DisplayName,
            file.FileName,
            file.DownloadUrl ?? string.Empty,
            file.FileDate,
            string.Join(", ", gameVersions.Take(3)));
    }

    private static string? MapModLoaderType(string modLoader)
    {
        var normalized = modLoader.Trim().ToLowerInvariant();
        return normalized switch
        {
            "forge" => "1",
            "fabric" => "4",
            "quilt" => "5",
            "neoforge" => "6",
            _ => null
        };
    }

    private static Modpack MapModpack(CurseForgeMod mod)
    {
        var latestFile = mod.LatestFilesIndexes.FirstOrDefault();
        var minecraftVersion = latestFile?.GameVersion
                               ?? mod.LatestFiles.FirstOrDefault()?.GameVersions.FirstOrDefault()
                               ?? "Unknown";
        var author = mod.Authors.FirstOrDefault()?.Name ?? "Unknown author";
        var category = mod.Categories.FirstOrDefault()?.Name ?? "Modpack";
        var iconUrl = mod.Logo?.ThumbnailUrl ?? mod.Logo?.Url;

        return new Modpack(
            mod.Id.ToString(),
            mod.Name,
            author,
            mod.Summary,
            minecraftVersion,
            category,
            mod.Links?.WebsiteUrl ?? string.Empty,
            mod.DownloadCount,
            false,
            false)
        {
            Provider = "CurseForge",
            CurseForgeProjectId = mod.Id,
            CurseForgeFileId = latestFile?.FileId ?? mod.LatestFiles.FirstOrDefault()?.Id ?? 0,
            Slug = mod.Slug,
            IconUrl = iconUrl
        };
    }

    private static string NormalizeSearchFilter(string query, string? category)
    {
        if (!string.IsNullOrWhiteSpace(query))
        {
            return query.Trim();
        }

        return string.IsNullOrWhiteSpace(category) || category.Equals("All", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : category.Trim();
    }

    private int? ResolveModpackCategoryId(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)
            || category.Equals("All", StringComparison.OrdinalIgnoreCase)
            || _modpackCategoryIdsByName is null)
        {
            return null;
        }

        return _modpackCategoryIdsByName.TryGetValue(category.Trim(), out var id) ? id : null;
    }

    private async Task EnsureModpackCategoriesLoadedAsync(CancellationToken cancellationToken)
    {
        if (_modpackCategoryNames is { Count: > 0 })
        {
            return;
        }

        var cachePath = Path.Combine(appDataPaths.ConfigDirectory, ModpackCategoriesCacheFileName);
        try
        {
            if (File.Exists(cachePath))
            {
                await using var cacheStream = File.OpenRead(cachePath);
                var cached = await JsonSerializer.DeserializeAsync<List<CurseForgeCategoryCacheEntry>>(
                    cacheStream,
                    JsonOptions,
                    cancellationToken);
                if (cached is { Count: > 0 })
                {
                    ApplyModpackCategoryCache(cached);
                    return;
                }
            }
        }
        catch
        {
            // Fall through to network fetch.
        }

        try
        {
            var apiKey = GetApiKey();
            var uri = BuildUri("/v1/categories", new Dictionary<string, string?>
            {
                ["gameId"] = MinecraftGameId.ToString(),
                ["classId"] = MinecraftModpacksClassId.ToString()
            });
            using var request = CreateRequest(HttpMethod.Get, uri, apiKey);
            using var response = await SendMarketplaceAsync(request, cancellationToken);
            var payload = await ReadApiResponseAsync<CurseForgeListResponse<CurseForgeCategoryDto>>(
                response,
                cancellationToken);
            var entries = payload.Data
                .Where(category => category.Id > 0 && !string.IsNullOrWhiteSpace(category.Name))
                .Where(category => category.IsClass != true)
                .Select(category => new CurseForgeCategoryCacheEntry
                {
                    Id = category.Id,
                    Name = category.Name.Trim()
                })
                .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (entries.Count == 0)
            {
                ApplyFallbackModpackCategories();
                return;
            }

            ApplyModpackCategoryCache(entries);
            try
            {
                Directory.CreateDirectory(appDataPaths.ConfigDirectory);
                await using var writeStream = File.Create(cachePath);
                await JsonSerializer.SerializeAsync(writeStream, entries, JsonOptions, cancellationToken);
            }
            catch
            {
                // Disk cache is best-effort.
            }
        }
        catch
        {
            ApplyFallbackModpackCategories();
        }
    }

    private void ApplyModpackCategoryCache(IReadOnlyList<CurseForgeCategoryCacheEntry> entries)
    {
        _modpackCategoryIdsByName = entries.ToDictionary(
            entry => entry.Name,
            entry => entry.Id,
            StringComparer.OrdinalIgnoreCase);
        _modpackCategoryNames = entries
            .Select(entry => entry.Name)
            .ToList();
    }

    private void ApplyFallbackModpackCategories()
    {
        _modpackCategoryIdsByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        _modpackCategoryNames = FallbackModpackCategories;
    }

    private sealed class CurseForgeCategoryCacheEntry
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    private sealed class CurseForgeCategoryDto
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public bool? IsClass { get; set; }
    }

    private async Task<MinecraftInstance> PersistCachedIconAsync(
        MinecraftInstance instance,
        string? iconUrl,
        CancellationToken cancellationToken)
    {
        try
        {
            var iconPath = await iconCacheService.EnsureCachedAsync(instance.Id, iconUrl, cancellationToken);
            if (string.IsNullOrWhiteSpace(iconPath) && string.IsNullOrWhiteSpace(iconUrl))
            {
                return instance;
            }

            return await instanceService.SetInstanceIconAsync(instance.Id, iconUrl, iconPath, cancellationToken);
        }
        catch
        {
            return instance;
        }
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, Uri uri, string apiKey)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        return request;
    }

    private async Task<HttpResponseMessage> SendMarketplaceAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using var timeout = HttpRequestTimeouts.CreateLinked(cancellationToken, HttpRequestTimeouts.MarketplaceApi);
        return await httpClient.SendAsync(request, timeout.Token);
    }

    private async Task<HttpResponseMessage> GetMarketplaceAsync(
        string requestUri,
        CancellationToken cancellationToken)
    {
        using var timeout = HttpRequestTimeouts.CreateLinked(cancellationToken, HttpRequestTimeouts.MarketplaceApi);
        return await httpClient.GetAsync(requestUri, timeout.Token);
    }

    private static async Task<T> ReadApiResponseAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"CurseForge API request failed with {(int)response.StatusCode} {response.ReasonPhrase}: {body}");
        }

        return JsonSerializer.Deserialize<T>(body, JsonOptions)
               ?? throw new InvalidOperationException("CurseForge API returned an empty response.");
    }

    private static Uri BuildUri(string path, IReadOnlyDictionary<string, string?> query)
    {
        var builder = new UriBuilder($"{BaseUrl}{path}");
        var queryString = string.Join(
            "&",
            query
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
                .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}"));
        builder.Query = queryString;
        return builder.Uri;
    }

    private static string GetApiKey()
    {
        var apiKey = Environment.GetEnvironmentVariable(DeveloperApiKeyEnvironmentVariable)?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            apiKey = BundledCurseForgeApiKey.Trim();
        }

        return string.IsNullOrWhiteSpace(apiKey)
            ? throw new InvalidOperationException(
                "MinePortal is missing its CurseForge API key. This is application configuration, not a user setting.")
            : apiKey;
    }

    private static string GetSafeFileNameFromUri(Uri uri)
    {
        var fileName = Uri.UnescapeDataString(Path.GetFileName(uri.LocalPath));
        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidCharacter, '-');
        }

        return fileName;
    }

    private static Uri BuildForgeCdnUri(int fileId, string fileName)
    {
        var majorFileId = fileId / 1000;
        var minorFileId = fileId % 1000;
        var escapedFileName = Uri.EscapeDataString(fileName);

        return new Uri($"https://edge.forgecdn.net/files/{majorFileId}/{minorFileId:000}/{escapedFileName}");
    }

    private sealed class CurseForgeListResponse<T>
    {
        public List<T> Data { get; set; } = [];
    }

    private sealed class CurseForgeDataResponse<T>
    {
        public T? Data { get; set; }
    }

    private sealed class CurseForgeManagedFile
    {
        public CurseForgeManagedFile()
        {
        }

        public CurseForgeManagedFile(int projectId, int fileId, string fileName)
        {
            ProjectId = projectId;
            FileId = fileId;
            FileName = fileName;
        }

        public int ProjectId { get; set; }

        public int FileId { get; set; }

        public string FileName { get; set; } = string.Empty;

        // Expected size/hash from CurseForge metadata; 0/null in snapshots written before
        // hashes were tracked, or when the API did not report them.
        public long FileLength { get; set; }

        public string? Sha1 { get; set; }
    }

    private sealed class CurseForgeFileHash
    {
        public string Value { get; set; } = string.Empty;

        public int Algo { get; set; }
    }

    private sealed class CurseForgeFingerprintMatches
    {
        public List<CurseForgeFingerprintMatch> ExactMatches { get; set; } = [];
    }

    private sealed class CurseForgeFingerprintMatch
    {
        public int Id { get; set; }

        public CurseForgeFile? File { get; set; }
    }

    private sealed record CurseForgeInstallTarget(
        int ProjectId,
        int FileId,
        string DestinationDirectory,
        bool TrackInManagedSnapshot);

    private sealed class CurseForgeMod
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Slug { get; set; } = string.Empty;

        [JsonPropertyName("summary")]
        public string Summary { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        public long DownloadCount { get; set; }

        public CurseForgeLinks? Links { get; set; }

        public CurseForgeAsset? Logo { get; set; }

        public List<CurseForgeAuthor> Authors { get; set; } = [];

        public List<CurseForgeCategory> Categories { get; set; } = [];

        public List<CurseForgeFileIndex> LatestFilesIndexes { get; set; } = [];

        public List<CurseForgeFile> LatestFiles { get; set; } = [];
    }

    private sealed class CurseForgeFile
    {
        public int Id { get; set; }

        public int ModId { get; set; }

        public string DisplayName { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public string DownloadUrl { get; set; } = string.Empty;

        public long FileLength { get; set; }

        public long FileFingerprint { get; set; }

        public List<CurseForgeFileHash>? Hashes { get; set; }

        public DateTimeOffset FileDate { get; set; }

        public int ReleaseType { get; set; }

        public bool IsServerPack { get; set; }

        public List<string> GameVersions { get; set; } = [];

        public List<CurseForgeFileDependency> Dependencies { get; set; } = [];
    }

    private sealed class CurseForgeFileDependency
    {
        public int ModId { get; set; }

        public int RelationType { get; set; }
    }

    private sealed class CurseForgeFileIndex
    {
        public string GameVersion { get; set; } = string.Empty;

        public int FileId { get; set; }
    }

    private sealed class CurseForgeMinecraftModLoaderIndex
    {
        public string Name { get; set; } = string.Empty;

        public string GameVersion { get; set; } = string.Empty;

        public int Type { get; set; }

        public bool Latest { get; set; }

        public bool Recommended { get; set; }
    }

    private sealed class CurseForgeMinecraftModLoader
    {
        public string Name { get; set; } = string.Empty;

        public int Type { get; set; }

        public int InstallMethod { get; set; }

        public string MinecraftVersion { get; set; } = string.Empty;

        public string DownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("filename")]
        public string FileName { get; set; } = string.Empty;

        public string MavenVersionString { get; set; } = string.Empty;

        public string VersionJson { get; set; } = string.Empty;

        public string AdditionalFilesJson { get; set; } = string.Empty;

        public string InstallProfileJson { get; set; } = string.Empty;
    }

    private sealed class CurseForgeAuthor
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class CurseForgeCategory
    {
        public string Name { get; set; } = string.Empty;
    }

    private sealed class CurseForgeAsset
    {
        public string Url { get; set; } = string.Empty;

        public string ThumbnailUrl { get; set; } = string.Empty;
    }

    private sealed class CurseForgeLinks
    {
        public string WebsiteUrl { get; set; } = string.Empty;
    }

    private sealed class CurseForgeManifest
    {
        public string Name { get; set; } = string.Empty;

        public CurseForgeManifestMinecraft Minecraft { get; set; } = new();

        public List<CurseForgeManifestFile> Files { get; set; } = [];
    }

    private sealed class CurseForgeManifestMinecraft
    {
        public string Version { get; set; } = string.Empty;

        public List<CurseForgeManifestModLoader> ModLoaders { get; set; } = [];
    }

    private sealed class CurseForgeManifestModLoader
    {
        public string Id { get; set; } = string.Empty;

        public bool Primary { get; set; }
    }

    private sealed class CurseForgeManifestFile
    {
        public int ProjectId { get; set; }

        public int FileId { get; set; }

        public bool Required { get; set; }
    }
}
