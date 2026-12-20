using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MinePortal.Helpers;

namespace MinePortal.Services.Content;

public sealed class ModrinthService(
    HttpClient httpClient,
    IInstanceService instanceService,
    IInstanceIconCacheService iconCacheService,
    ILauncherDownloadReporter downloadReporter,
    IAppDataPaths appDataPaths,
    ISettingsService settingsService) : IModrinthService
{
    private const string BaseUrl = "https://api.modrinth.com/v2";
    private const string ManagedFilesSnapshotFileName = "mineportal-modrinth-managed-files.json";
    private const string ManagedContentSnapshotFileName = "mineportal-modrinth-content-files.json";
    private const string ModpackCategoriesCacheFileName = "modrinth-modpack-categories.json";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        // Modrinth v2 is snake_case (icon_url, project_id); Web defaults alone expect camelCase.
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] FallbackModpackCategories =
    [
        "Adventure", "Challenging", "Combat", "Economy", "Kitchen Sink", "Lightweight", "Magic",
        "Multiplayer", "Optimization", "Quests", "Technology"
    ];

    private IReadOnlyList<string>? _modpackCategoryNames;

    public async Task<IReadOnlyList<string>> GetModpackCategoriesAsync(CancellationToken cancellationToken = default)
    {
        await EnsureModpackCategoriesLoadedAsync(cancellationToken);
        return _modpackCategoryNames ?? FallbackModpackCategories;
    }

    public async Task<IReadOnlyList<Modpack>> SearchModpacksAsync(
        string query,
        string? category = null,
        int offset = 0,
        int pageSize = 25,
        string? minecraftVersion = null,
        string? modLoader = null,
        CancellationToken cancellationToken = default)
    {
        var facetGroups = new List<string[]> { new[] { "project_type:modpack" } };
        var categorySlug = MapModpackCategoryFacet(category);
        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            facetGroups.Add(new[] { $"categories:{categorySlug}" });
        }

        if (!string.IsNullOrWhiteSpace(minecraftVersion)
            && !minecraftVersion.Equals("Any", StringComparison.OrdinalIgnoreCase))
        {
            facetGroups.Add(new[] { $"versions:{minecraftVersion.Trim()}" });
        }

        var loaderCategory = MapLoaderSearchCategory(modLoader);
        if (!string.IsNullOrWhiteSpace(loaderCategory))
        {
            facetGroups.Add(new[] { $"categories:{loaderCategory}" });
        }

        var facets = JsonSerializer.Serialize(facetGroups);
        var safePageSize = Math.Clamp(pageSize, 1, 100);
        var safeOffset = Math.Max(0, offset);
        var uri =
            $"{BaseUrl}/search?limit={safePageSize}&offset={safeOffset}&index=relevance&facets={Uri.EscapeDataString(facets)}";
        if (!string.IsNullOrWhiteSpace(query))
        {
            uri += $"&query={Uri.EscapeDataString(query.Trim())}";
        }

        using var request = CreateRequest(HttpMethod.Get, uri);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ModrinthSearchResponse>(JsonOptions, cancellationToken)
                      ?? new ModrinthSearchResponse();

        return payload.Hits
            .Select(MapModpack)
            .ToList();
    }

    public async Task<IReadOnlyList<ContentMod>> SearchModsAsync(
        string query,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default) =>
        await SearchContentAsync(query, "mod", minecraftVersion, modLoader, cancellationToken);

    public async Task<IReadOnlyList<ContentMod>> SearchContentAsync(
        string query,
        string projectType,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectType))
        {
            throw new ArgumentException("Project type is required.", nameof(projectType));
        }

        var normalizedProjectType = projectType.Trim().ToLowerInvariant();
        var facetGroups = new List<string[]> { new[] { $"project_type:{normalizedProjectType}" } };
        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            facetGroups.Add(new[] { $"versions:{minecraftVersion.Trim()}" });
        }

        if (string.Equals(normalizedProjectType, "mod", StringComparison.Ordinal))
        {
            var loaderCategory = MapLoaderSearchCategory(modLoader);
            if (!string.IsNullOrWhiteSpace(loaderCategory))
            {
                facetGroups.Add(new[] { $"categories:{loaderCategory}" });
            }
        }

        var facets = JsonSerializer.Serialize(facetGroups);
        var uri = $"{BaseUrl}/search?limit=25&index=relevance&facets={Uri.EscapeDataString(facets)}";
        if (!string.IsNullOrWhiteSpace(query))
        {
            uri += $"&query={Uri.EscapeDataString(query.Trim())}";
        }

        using var request = CreateRequest(HttpMethod.Get, uri);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ModrinthSearchResponse>(JsonOptions, cancellationToken)
                      ?? new ModrinthSearchResponse();

        return payload.Hits
            .Select(MapContentMod)
            .Where(mod => !string.IsNullOrWhiteSpace(mod.ModrinthProjectId))
            .ToList();
    }

    public async Task<IReadOnlyList<ContentModFile>> GetModVersionsAsync(
        string projectId,
        string? minecraftVersion,
        string? modLoader,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            throw new ArgumentException("Project id is required.", nameof(projectId));
        }

        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(minecraftVersion))
        {
            query.Add($"game_versions={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { minecraftVersion.Trim() }))}");
        }

        var loaderFamily = MapLoaderSearchCategory(modLoader);
        if (!string.IsNullOrWhiteSpace(loaderFamily))
        {
            query.Add($"loaders={Uri.EscapeDataString(JsonSerializer.Serialize(new[] { loaderFamily }))}");
        }

        var uri = $"{BaseUrl}/project/{Uri.EscapeDataString(projectId.Trim())}/version";
        if (query.Count > 0)
        {
            uri += "?" + string.Join('&', query);
        }

        using var request = CreateRequest(HttpMethod.Get, uri);
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var versions = await response.Content.ReadFromJsonAsync<List<ModrinthVersion>>(JsonOptions, cancellationToken)
                       ?? [];

        return versions
            .Select(MapContentModFile)
            .ToList();
    }

    public async Task InstallModAsync(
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

        if (string.IsNullOrWhiteSpace(file.Id))
        {
            throw new InvalidOperationException("The selected mod version is missing its Modrinth version id.");
        }

        var gameDirectory = Path.GetFullPath(instance.GameDirectory);
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        var targetDirectory = category switch
        {
            InstanceContentCategory.ResourcePacks => Path.Combine(gameDirectory, "resourcepacks"),
            InstanceContentCategory.ShaderPacks => Path.Combine(gameDirectory, "shaderpacks"),
            _ => modsDirectory
        };
        Directory.CreateDirectory(targetDirectory);
        Directory.CreateDirectory(modsDirectory);

        var operation = downloadReporter.StartOperation(
            $"Install {mod.Name}",
            $"Downloading {file.FileName} for {instance.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var installedVersionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await InstallModVersionRecursiveAsync(
                file.Id,
                targetDirectory,
                modsDirectory,
                operationId,
                installedVersionIds,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(mod.ModrinthProjectId))
            {
                await MergeManagedContentSnapshotAsync(
                    gameDirectory,
                    [
                        new ModrinthManagedContentFile
                        {
                            ProjectId = mod.ModrinthProjectId.Trim(),
                            VersionId = file.Id.Trim(),
                            FileName = file.FileName,
                            Name = mod.Name,
                            Category = category.ToString()
                        }
                    ],
                    cancellationToken);
            }

            downloadReporter.CompleteOperation(operationId, $"{mod.Name} installed into {instance.Name}.");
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

    public async Task<IReadOnlyList<ModpackFileVersion>> GetModpackVersionsAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            throw new ArgumentException("Project id is required.", nameof(projectId));
        }

        using var request = CreateRequest(HttpMethod.Get, $"{BaseUrl}/project/{Uri.EscapeDataString(projectId)}/version");
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var versions = await response.Content.ReadFromJsonAsync<List<ModrinthVersion>>(JsonOptions, cancellationToken)
                       ?? [];

        return versions
            .Select((version, index) => new ModpackFileVersion(
                index + 1,
                version.Name,
                version.Files.FirstOrDefault(file => file.Primary)?.Filename
                ?? version.Files.FirstOrDefault()?.Filename
                ?? version.Name,
                version.DatePublished,
                string.Join(", ", version.GameVersions.Take(3)),
                version.GameVersions)
            {
                ModrinthVersionId = version.Id
            })
            .ToList();
    }

    public async Task<string?> GetProjectIconUrlAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var project = await GetProjectAsync(projectId, cancellationToken);
        return string.IsNullOrWhiteSpace(project?.IconUrl) ? null : project.IconUrl;
    }

    public async Task<string?> GetProjectDescriptionHtmlAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var project = await GetProjectAsync(projectId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(project?.Body))
        {
            return project.Body;
        }

        if (!string.IsNullOrWhiteSpace(project?.Description))
        {
            return $"<p>{System.Net.WebUtility.HtmlEncode(project.Description)}</p>";
        }

        return null;
    }

    public async Task<string?> GetVersionChangelogHtmlAsync(
        string versionId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(versionId))
        {
            return null;
        }

        try
        {
            using var response = await GetMarketplaceAsync(
                $"{BaseUrl}/version/{Uri.EscapeDataString(versionId.Trim())}",
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var version = await response.Content.ReadFromJsonAsync<ModrinthVersion>(JsonOptions, cancellationToken);
            if (string.IsNullOrWhiteSpace(version?.Changelog))
            {
                return null;
            }

            return FormatChangelogHtml(version.Changelog);
        }
        catch
        {
            return null;
        }
    }

    private static string FormatChangelogHtml(string changelog)
    {
        var trimmed = changelog.Trim();
        if (trimmed.Contains('<', StringComparison.Ordinal)
            && trimmed.Contains('>', StringComparison.Ordinal))
        {
            return trimmed;
        }

        return $"<pre style=\"white-space:pre-wrap;font-family:Segoe UI,sans-serif\">{System.Net.WebUtility.HtmlEncode(trimmed)}</pre>";
    }

    public async Task<string?> GetProjectWebsiteUrlAsync(string projectId, CancellationToken cancellationToken = default)
    {
        var project = await GetProjectAsync(projectId, cancellationToken);
        if (!string.IsNullOrWhiteSpace(project?.Slug))
        {
            return $"https://modrinth.com/modpack/{project.Slug}";
        }

        if (!string.IsNullOrWhiteSpace(projectId))
        {
            return $"https://modrinth.com/modpack/{projectId.Trim()}";
        }

        return null;
    }

    private async Task<ModrinthProject?> GetProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(projectId))
        {
            return null;
        }

        using var request = CreateRequest(HttpMethod.Get, $"{BaseUrl}/project/{Uri.EscapeDataString(projectId.Trim())}");
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ModrinthProject>(JsonOptions, cancellationToken);
    }

    public async Task<MinecraftInstance> InstallModpackAsync(
        Modpack modpack,
        ModpackInstallOptions options,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(modpack.ModrinthProjectId))
        {
            throw new InvalidOperationException("Selected modpack is missing its Modrinth project id.");
        }

        var versionId = !string.IsNullOrWhiteSpace(options.ModrinthVersionId)
            ? options.ModrinthVersionId
            : modpack.ModrinthVersionId;
        if (string.IsNullOrWhiteSpace(versionId))
        {
            throw new InvalidOperationException("Choose a Modrinth modpack version.");
        }

        var operation = downloadReporter.StartOperation(
            $"Install {modpack.Name}",
            $"Preparing Modrinth modpack {modpack.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            var version = await GetVersionAsync(versionId, cancellationToken);
            var primaryFile = version.Files.FirstOrDefault(file => file.Primary)
                              ?? version.Files.FirstOrDefault()
                              ?? throw new InvalidOperationException("The Modrinth version has no downloadable files.");

            var configuredDirectory = options.Configuration.GameDirectory.Trim();
            var installRoot = string.IsNullOrWhiteSpace(configuredDirectory)
                ? Path.Combine(appDataPaths.InstancesDirectory, Guid.NewGuid().ToString("N"))
                : configuredDirectory;
            Directory.CreateDirectory(installRoot);

            var archivePath = Path.Combine(Path.GetTempPath(), "MinePortal", "modrinth", $"{version.Id}.mrpack");
            Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
            await DownloadFileAsync(primaryFile.Url, archivePath, operationId, cancellationToken);

            var index = await ApplyMrpackToDirectoryAsync(archivePath, installRoot, operationId, cancellationToken);
            var minecraftVersion = index.Dependencies.Minecraft
                                   ?? version.GameVersions.FirstOrDefault()
                                   ?? options.Configuration.MinecraftVersion;
            var loaderVersion = ResolveLoaderVersion(index.Dependencies);

            options.Configuration.MinecraftVersion = minecraftVersion;
            options.Configuration.GameDirectory = installRoot;

            var instance = await instanceService.CreateModrinthInstanceAsync(
                options.Configuration,
                loaderVersion,
                modpack.ModrinthProjectId,
                version.Id,
                modpack.Slug,
                modpack.IconUrl,
                cancellationToken);

            try
            {
                var iconPath = await iconCacheService.EnsureCachedAsync(instance.Id, modpack.IconUrl, cancellationToken);
                if (!string.IsNullOrWhiteSpace(iconPath) || !string.IsNullOrWhiteSpace(modpack.IconUrl))
                {
                    instance = await instanceService.SetInstanceIconAsync(
                        instance.Id,
                        modpack.IconUrl,
                        iconPath,
                        cancellationToken);
                }
            }
            catch
            {
                // Icon caching is best-effort after a successful install.
            }

            downloadReporter.CompleteOperation(operationId, $"{modpack.Name} installed.");
            return instance;
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"Install of {modpack.Name} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    public async Task<PackUpdatePreview?> GetUpdatePreviewAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (instance.Type != InstanceType.Modrinth || string.IsNullOrWhiteSpace(instance.ModrinthProjectId))
        {
            return null;
        }

        var latest = await GetLatestCompatibleVersionAsync(
            instance.ModrinthProjectId,
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            cancellationToken);
        if (latest is null
            || string.IsNullOrWhiteSpace(latest.Id)
            || string.Equals(latest.Id, instance.ModrinthVersionId, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var targetLabel = !string.IsNullOrWhiteSpace(latest.Name)
            ? latest.Name.Trim()
            : latest.Id;
        var changelog = !string.IsNullOrWhiteSpace(latest.Changelog)
            ? FormatChangelogHtml(latest.Changelog)
            : await GetVersionChangelogHtmlAsync(latest.Id, cancellationToken);

        return new PackUpdatePreview(instance.Name, targetLabel, changelog);
    }

    public async Task<MinecraftInstance> CheckForUpdatesAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        EnsureModrinthInstance(instance, requireVersionId: true, requireGameDirectory: false);

        var latest = await GetLatestCompatibleVersionAsync(
            instance.ModrinthProjectId,
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            cancellationToken);
        var hasUpdate = latest is not null
                        && !string.IsNullOrWhiteSpace(latest.Id)
                        && !string.Equals(latest.Id, instance.ModrinthVersionId, StringComparison.OrdinalIgnoreCase);

        return await instanceService.SetInstanceUpdateStateAsync(instance.Id, hasUpdate, cancellationToken);
    }

    public async Task<MinecraftInstance> InstallUpdateAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        EnsureModrinthInstance(instance, requireVersionId: true, requireGameDirectory: true);

        var latest = await GetLatestCompatibleVersionAsync(
            instance.ModrinthProjectId,
            instance.MinecraftVersion,
            instance.ModLoaderVersion,
            cancellationToken);
        if (latest is null || string.IsNullOrWhiteSpace(latest.Id))
        {
            throw new InvalidOperationException(
                $"Modrinth project {instance.ModrinthProjectId} does not have a compatible update for Minecraft {instance.MinecraftVersion}.");
        }

        if (string.Equals(latest.Id, instance.ModrinthVersionId, StringComparison.OrdinalIgnoreCase))
        {
            return await instanceService.SetInstanceUpdateStateAsync(instance.Id, false, cancellationToken);
        }

        return await ApplyVersionToInstanceAsync(
            instance,
            latest,
            $"Update {instance.Name}",
            $"Installing Modrinth version {latest.Name} for {instance.Name}.",
            cancellationToken);
    }

    public async Task<MinecraftInstance> RepairInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        EnsureModrinthInstance(instance, requireVersionId: true, requireGameDirectory: true);

        var version = await GetVersionAsync(instance.ModrinthVersionId, cancellationToken);
        var operation = downloadReporter.StartOperation(
            $"Repair {instance.Name}",
            $"Repairing Modrinth instance {instance.Name}.",
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            Directory.CreateDirectory(instance.GameDirectory);
            await DownloadAndApplyVersionAsync(version, instance.GameDirectory, operationId, cancellationToken);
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

    public async Task<MinecraftInstance> InstallModpackVersionAsync(
        MinecraftInstance instance,
        string modrinthVersionId,
        CancellationToken cancellationToken = default)
    {
        EnsureModrinthInstance(instance, requireVersionId: false, requireGameDirectory: true);

        if (string.IsNullOrWhiteSpace(modrinthVersionId))
        {
            throw new ArgumentException("Modrinth version id is required.", nameof(modrinthVersionId));
        }

        if (string.Equals(modrinthVersionId, instance.ModrinthVersionId, StringComparison.OrdinalIgnoreCase))
        {
            return await instanceService.SetInstanceUpdateStateAsync(instance.Id, false, cancellationToken);
        }

        var version = await GetVersionAsync(modrinthVersionId, cancellationToken);
        return await ApplyVersionToInstanceAsync(
            instance,
            version,
            $"Update {instance.Name}",
            $"Installing Modrinth version {version.Name} for {instance.Name}.",
            cancellationToken);
    }

    private async Task InstallModVersionRecursiveAsync(
        string versionId,
        string targetDirectory,
        string modsDirectory,
        string operationId,
        ISet<string> installedVersionIds,
        CancellationToken cancellationToken)
    {
        if (!installedVersionIds.Add(versionId))
        {
            return;
        }

        var version = await GetVersionAsync(versionId, cancellationToken);
        foreach (var dependency in version.Dependencies)
        {
            if (!string.Equals(dependency.DependencyType, "required", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dependencyVersionId = dependency.VersionId;
            if (string.IsNullOrWhiteSpace(dependencyVersionId)
                && !string.IsNullOrWhiteSpace(dependency.ProjectId))
            {
                var resolved = await ResolveLatestVersionForProjectAsync(dependency.ProjectId, cancellationToken);
                dependencyVersionId = resolved?.Id;
            }

            if (string.IsNullOrWhiteSpace(dependencyVersionId))
            {
                continue;
            }

            await InstallModVersionRecursiveAsync(
                dependencyVersionId,
                modsDirectory,
                modsDirectory,
                operationId,
                installedVersionIds,
                cancellationToken);
        }

        var primaryFile = version.Files.FirstOrDefault(file => file.Primary)
                          ?? version.Files.FirstOrDefault()
                          ?? throw new InvalidOperationException(
                              $"Modrinth version {version.Name} has no downloadable files.");

        var destinationPath = Path.Combine(targetDirectory, primaryFile.Filename);
        await DownloadFileAsync(primaryFile.Url, destinationPath, operationId, cancellationToken);
    }

    private async Task<ModrinthVersion?> ResolveLatestVersionForProjectAsync(
        string projectId,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(
            HttpMethod.Get,
            $"{BaseUrl}/project/{Uri.EscapeDataString(projectId.Trim())}/version");
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var versions = await response.Content.ReadFromJsonAsync<List<ModrinthVersion>>(JsonOptions, cancellationToken)
                       ?? [];

        return versions
            .OrderByDescending(version => version.DatePublished)
            .ThenByDescending(version => version.Id, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private async Task<MinecraftInstance> ApplyVersionToInstanceAsync(
        MinecraftInstance instance,
        ModrinthVersion version,
        string operationName,
        string operationDescription,
        CancellationToken cancellationToken)
    {
        var operation = downloadReporter.StartOperation(
            operationName,
            operationDescription,
            cancellationToken,
            persistToHistory: true);
        var operationId = operation.Id;
        cancellationToken = operation.CancellationToken;

        try
        {
            Directory.CreateDirectory(instance.GameDirectory);
            var index = await DownloadAndApplyVersionAsync(
                version,
                instance.GameDirectory,
                operationId,
                cancellationToken);

            var minecraftVersion = index.Dependencies.Minecraft
                                   ?? version.GameVersions.FirstOrDefault()
                                   ?? instance.MinecraftVersion;
            var loaderVersion = ResolveLoaderVersion(index.Dependencies) ?? instance.ModLoaderVersion;

            var latestCompatible = await GetLatestCompatibleVersionAsync(
                instance.ModrinthProjectId,
                minecraftVersion,
                loaderVersion,
                cancellationToken);
            var hasUpdate = latestCompatible is not null
                            && !string.IsNullOrWhiteSpace(latestCompatible.Id)
                            && !string.Equals(latestCompatible.Id, version.Id, StringComparison.OrdinalIgnoreCase);

            var updated = await instanceService.UpdateModrinthMetadataAsync(
                instance.Id,
                version.Id,
                minecraftVersion,
                loaderVersion,
                hasUpdate,
                cancellationToken);

            downloadReporter.CompleteOperation(operationId, $"{updated.Name} updated to Modrinth version {version.Name}.");
            return updated;
        }
        catch (OperationCanceledException)
        {
            downloadReporter.CancelOperation(operationId, $"{operationName} was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            downloadReporter.FailOperation(operationId, exception.Message);
            throw;
        }
    }

    private async Task<ModrinthIndex> DownloadAndApplyVersionAsync(
        ModrinthVersion version,
        string gameDirectory,
        string operationId,
        CancellationToken cancellationToken)
    {
        var primaryFile = version.Files.FirstOrDefault(file => file.Primary)
                          ?? version.Files.FirstOrDefault()
                          ?? throw new InvalidOperationException("The Modrinth version has no downloadable files.");

        var archivePath = Path.Combine(Path.GetTempPath(), "MinePortal", "modrinth", $"{version.Id}.mrpack");
        Directory.CreateDirectory(Path.GetDirectoryName(archivePath)!);
        await DownloadFileAsync(primaryFile.Url, archivePath, operationId, cancellationToken);
        return await ApplyMrpackToDirectoryAsync(archivePath, gameDirectory, operationId, cancellationToken);
    }

    private async Task<ModrinthVersion> GetVersionAsync(string versionId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"{BaseUrl}/version/{Uri.EscapeDataString(versionId)}");
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ModrinthVersion>(JsonOptions, cancellationToken)
               ?? throw new InvalidOperationException("Modrinth version metadata was empty.");
    }

    private async Task<ModrinthVersion?> GetLatestCompatibleVersionAsync(
        string projectId,
        string minecraftVersion,
        string? modLoaderVersion,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(
            HttpMethod.Get,
            $"{BaseUrl}/project/{Uri.EscapeDataString(projectId.Trim())}/version");
        using var response = await SendMarketplaceAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var versions = await response.Content.ReadFromJsonAsync<List<ModrinthVersion>>(JsonOptions, cancellationToken)
                       ?? [];

        var loaderFamily = ResolveLoaderFamily(modLoaderVersion);
        var channel = await ResolvePackUpdateChannelAsync(cancellationToken);
        var compatible = versions
            .Where(version => version.GameVersions.Any(candidate =>
                string.Equals(candidate, minecraftVersion, StringComparison.OrdinalIgnoreCase)))
            .Where(version => loaderFamily is null
                              || version.Loaders.Count == 0
                              || version.Loaders.Any(loader =>
                                  string.Equals(loader, loaderFamily, StringComparison.OrdinalIgnoreCase)))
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

    private static ModrinthVersion? SelectByUpdateChannel(
        IReadOnlyList<ModrinthVersion> compatible,
        PackUpdateChannel channel)
    {
        static ModrinthVersion? Newest(IEnumerable<ModrinthVersion> versions) =>
            versions
                .OrderByDescending(version => version.DatePublished)
                .ThenByDescending(version => version.Id, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

        static bool IsAllowed(string? versionType, PackUpdateChannel channel)
        {
            var type = (versionType ?? "release").Trim().ToLowerInvariant();
            return channel switch
            {
                PackUpdateChannel.Alpha => type is "release" or "beta" or "alpha",
                PackUpdateChannel.Beta => type is "release" or "beta",
                _ => type is "release"
            };
        }

        if (channel == PackUpdateChannel.Release)
        {
            return Newest(compatible.Where(version => IsAllowed(version.VersionType, PackUpdateChannel.Release)))
                   ?? Newest(compatible);
        }

        return Newest(compatible.Where(version => IsAllowed(version.VersionType, channel)))
               ?? Newest(compatible);
    }

    public async Task<IReadOnlyList<ContentUpdateInfo>> CheckContentUpdatesAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            return [];
        }

        var managed = await ReadManagedContentSnapshotAsync(instance.GameDirectory, cancellationToken);
        if (managed.Count == 0)
        {
            return [];
        }

        var updates = new List<ContentUpdateInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in managed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(entry.ProjectId) || !seen.Add(entry.ProjectId))
            {
                continue;
            }

            var latest = await GetLatestCompatibleVersionAsync(
                entry.ProjectId,
                instance.MinecraftVersion,
                instance.ModLoaderVersion,
                cancellationToken);
            if (latest is null || string.IsNullOrWhiteSpace(latest.Id))
            {
                continue;
            }

            var hasUpdate = !string.Equals(latest.Id, entry.VersionId, StringComparison.OrdinalIgnoreCase);
            Enum.TryParse<InstanceContentCategory>(entry.Category, ignoreCase: true, out var category);
            if (category == 0 && !string.Equals(entry.Category, nameof(InstanceContentCategory.Mods), StringComparison.OrdinalIgnoreCase))
            {
                category = InstanceContentCategory.Mods;
            }

            updates.Add(new ContentUpdateInfo
            {
                Id = $"mr:{entry.ProjectId}",
                Provider = "Modrinth",
                ProjectId = entry.ProjectId,
                Name = string.IsNullOrWhiteSpace(entry.Name) ? entry.FileName : entry.Name,
                FileName = entry.FileName,
                CurrentFileId = entry.VersionId,
                LatestFileId = latest.Id,
                LatestDisplayName = latest.Name,
                HasUpdate = hasUpdate,
                Category = category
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
        foreach (var item in updates.Where(u => u.HasUpdate && selectedIds.Contains(u.Id, StringComparer.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(item.FileName))
            {
                var folder = item.Category switch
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
                    // Best-effort.
                }
            }

            var mod = new ContentMod(
                item.ProjectId,
                item.Name,
                "Modrinth",
                string.Empty,
                "Modrinth",
                0,
                null)
            {
                ModrinthProjectId = item.ProjectId
            };
            var file = new ContentModFile(
                item.LatestFileId,
                item.LatestDisplayName,
                item.LatestDisplayName,
                string.Empty,
                DateTimeOffset.UtcNow,
                instance.MinecraftVersion);
            await InstallModAsync(instance, mod, file, item.Category, cancellationToken);
        }
    }

    private async Task<ModrinthIndex> ApplyMrpackToDirectoryAsync(
        string archivePath,
        string installRoot,
        string operationId,
        CancellationToken cancellationToken)
    {
        downloadReporter.ReportTaskProgress(operationId, "Extract pack", 0, 0, "Extracting Modrinth pack.");
        var extractRoot = Path.Combine(Path.GetTempPath(), "MinePortal", "modrinth-extract", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extractRoot);

        try
        {
            var previousManagedPaths = await ReadManagedFilesSnapshotAsync(installRoot, cancellationToken);

            await Task.Run(() => ZipFile.ExtractToDirectory(archivePath, extractRoot), cancellationToken);
            var indexPath = Path.Combine(extractRoot, "modrinth.index.json");
            if (!File.Exists(indexPath))
            {
                throw new InvalidDataException("The Modrinth pack is missing modrinth.index.json.");
            }

            await using var indexStream = File.OpenRead(indexPath);
            var index = await JsonSerializer.DeserializeAsync<ModrinthIndex>(indexStream, JsonOptions, cancellationToken)
                        ?? throw new InvalidDataException("Could not read modrinth.index.json.");

            var overridesPath = Path.Combine(extractRoot, "overrides");
            if (Directory.Exists(overridesPath))
            {
                await Task.Run(() => CopyDirectory(overridesPath, installRoot, cancellationToken), cancellationToken);
            }

            var modsDirectory = Path.Combine(installRoot, "mods");
            Directory.CreateDirectory(modsDirectory);
            var files = index.Files
                .Where(file => file.Path.StartsWith("mods/", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var managedPaths = new List<string>(files.Count);
            var completed = 0;
            var skippedCount = 0;
            var downloadFailures = new List<string>();
            downloadReporter.ReportTaskProgress(
                operationId,
                "Download mods",
                0,
                files.Count,
                $"Syncing {files.Count} Modrinth mod files (unchanged files are skipped).");

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = Path.Combine(installRoot, file.Path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

                try
                {
                    if (await IsExistingModrinthFileUnchangedAsync(destination, file, cancellationToken))
                    {
                        managedPaths.Add(NormalizeManagedPath(file.Path));
                        skippedCount++;
                    }
                    else
                    {
                        var url = file.Downloads.FirstOrDefault();
                        if (string.IsNullOrWhiteSpace(url))
                        {
                            downloadFailures.Add($"{file.Path}: no download URL");
                        }
                        else
                        {
                            await DownloadFileAsync(url, destination, operationId, cancellationToken);
                            managedPaths.Add(NormalizeManagedPath(file.Path));
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    downloadFailures.Add($"{file.Path}: {exception.Message}");
                }

                completed++;
                downloadReporter.ReportTaskProgress(
                    operationId,
                    "Download mods",
                    completed,
                    files.Count,
                    $"Synced {completed}/{files.Count} mod files.");
            }

            if (downloadFailures.Count > 0)
            {
                // Do not prune old managed mods when the new set is incomplete.
                throw new InvalidOperationException(
                    $"Failed to download {downloadFailures.Count}/{files.Count} Modrinth files. First failure: {downloadFailures[0]}");
            }

            downloadReporter.ReportTaskProgress(
                operationId,
                "Download mods",
                files.Count,
                files.Count,
                $"Synced {files.Count} Modrinth files ({files.Count - skippedCount} downloaded, {skippedCount} unchanged).");

            await WriteManagedFilesSnapshotAsync(installRoot, managedPaths, cancellationToken);
            var nextManagedPaths = managedPaths
                .Select(InstanceManagedFilesPruner.NormalizeRelativePath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            await Task.Run(
                () => InstanceManagedFilesPruner.PruneRemovedSnapshotFiles(
                    installRoot,
                    previousManagedPaths,
                    nextManagedPaths,
                    cancellationToken),
                cancellationToken);
            return index;
        }
        finally
        {
            try
            {
                if (Directory.Exists(extractRoot))
                {
                    Directory.Delete(extractRoot, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }

    private static void EnsureModrinthInstance(
        MinecraftInstance instance,
        bool requireVersionId,
        bool requireGameDirectory)
    {
        if (instance.Type != InstanceType.Modrinth || string.IsNullOrWhiteSpace(instance.ModrinthProjectId))
        {
            throw new InvalidOperationException($"{instance.Name} is not a Modrinth instance with persisted project metadata.");
        }

        if (requireVersionId && string.IsNullOrWhiteSpace(instance.ModrinthVersionId))
        {
            throw new InvalidOperationException($"{instance.Name} is missing its Modrinth version id.");
        }

        if (requireGameDirectory && string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new InvalidOperationException($"{instance.Name} is missing its game directory.");
        }
    }

    private static string? ResolveLoaderFamily(string? modLoaderVersion)
    {
        if (string.IsNullOrWhiteSpace(modLoaderVersion))
        {
            return null;
        }

        var value = modLoaderVersion.Trim().ToLowerInvariant();
        if (value.Contains("neoforge", StringComparison.Ordinal))
        {
            return "neoforge";
        }

        if (value.Contains("forge", StringComparison.Ordinal))
        {
            return "forge";
        }

        if (value.Contains("fabric", StringComparison.Ordinal))
        {
            return "fabric";
        }

        if (value.Contains("quilt", StringComparison.Ordinal))
        {
            return "quilt";
        }

        return null;
    }

    private static string NormalizeManagedPath(string relativePath) =>
        InstanceManagedFilesPruner.NormalizeRelativePath(relativePath);

    private static async Task WriteManagedFilesSnapshotAsync(
        string instanceDirectory,
        IReadOnlyList<string> files,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(instanceDirectory);
        var path = Path.Combine(instanceDirectory, ManagedFilesSnapshotFileName);
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await JsonSerializer.SerializeAsync(stream, files, JsonOptions, cancellationToken);
    }

    private static async Task<IReadOnlyList<string>?> ReadManagedFilesSnapshotAsync(
        string instanceDirectory,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(instanceDirectory, ManagedFilesSnapshotFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return await JsonSerializer.DeserializeAsync<List<string>>(stream, JsonOptions, cancellationToken);
    }

    private static async Task<IReadOnlyList<ModrinthManagedContentFile>> ReadManagedContentSnapshotAsync(
        string instanceDirectory,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(instanceDirectory, ManagedContentSnapshotFileName);
        if (!File.Exists(path))
        {
            return [];
        }

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return await JsonSerializer.DeserializeAsync<List<ModrinthManagedContentFile>>(stream, JsonOptions, cancellationToken)
               ?? [];
    }

    private static async Task MergeManagedContentSnapshotAsync(
        string instanceDirectory,
        IReadOnlyList<ModrinthManagedContentFile> newFiles,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(instanceDirectory);
        var existing = (await ReadManagedContentSnapshotAsync(instanceDirectory, cancellationToken)).ToList();
        foreach (var file in newFiles)
        {
            existing.RemoveAll(entry =>
                string.Equals(entry.ProjectId, file.ProjectId, StringComparison.OrdinalIgnoreCase));
            existing.Add(file);
        }

        var path = Path.Combine(instanceDirectory, ManagedContentSnapshotFileName);
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
        await JsonSerializer.SerializeAsync(stream, existing, JsonOptions, cancellationToken);
    }

    private static async Task<bool> IsExistingModrinthFileUnchangedAsync(
        string destinationPath,
        ModrinthIndexFile file,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(destinationPath))
        {
            return false;
        }

        var fileInfo = new FileInfo(destinationPath);
        if (fileInfo.Length <= 0)
        {
            return false;
        }

        if (file.FileSize > 0 && fileInfo.Length != file.FileSize)
        {
            return false;
        }

        if (TryGetPreferredHash(file.Hashes) is not { } expectedHash)
        {
            // Without an index hash we cannot safely skip; redownload.
            return false;
        }

        await using var stream = new FileStream(
            destinationPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            128 * 1024,
            useAsync: true);
        var actualHash = expectedHash.Algorithm switch
        {
            "sha512" => Convert.ToHexString(await SHA512.HashDataAsync(stream, cancellationToken)),
            "sha1" => Convert.ToHexString(await SHA1.HashDataAsync(stream, cancellationToken)),
            _ => null
        };

        return actualHash is not null
               && string.Equals(actualHash, expectedHash.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static (string Algorithm, string Value)? TryGetPreferredHash(Dictionary<string, string>? hashes)
    {
        if (hashes is null || hashes.Count == 0)
        {
            return null;
        }

        if (hashes.TryGetValue("sha512", out var sha512) && !string.IsNullOrWhiteSpace(sha512))
        {
            return ("sha512", sha512.Trim());
        }

        if (hashes.TryGetValue("sha1", out var sha1) && !string.IsNullOrWhiteSpace(sha1))
        {
            return ("sha1", sha1.Trim());
        }

        return null;
    }

    private async Task DownloadFileAsync(
        string url,
        string destinationPath,
        string operationId,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, url);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var partialPath = $"{destinationPath}.mineportal-part-{Guid.NewGuid():N}";
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = new FileStream(partialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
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

            File.Move(partialPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(partialPath))
            {
                File.Delete(partialPath);
            }
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, directory)));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = Path.Combine(destinationDirectory, Path.GetRelativePath(sourceDirectory, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private static string? ResolveLoaderVersion(ModrinthDependencies dependencies)
    {
        if (!string.IsNullOrWhiteSpace(dependencies.NeoForge))
        {
            return $"neoforge-{dependencies.NeoForge}";
        }

        if (!string.IsNullOrWhiteSpace(dependencies.Forge))
        {
            return $"forge-{dependencies.Forge}";
        }

        if (!string.IsNullOrWhiteSpace(dependencies.FabricLoader))
        {
            return $"fabric-loader-{dependencies.FabricLoader}";
        }

        if (!string.IsNullOrWhiteSpace(dependencies.QuiltLoader))
        {
            return $"quilt-loader-{dependencies.QuiltLoader}";
        }

        return null;
    }

    private static ContentMod MapContentMod(ModrinthSearchHit hit) =>
        new(
            hit.ProjectId,
            hit.Title,
            hit.Author ?? "Unknown author",
            hit.Description ?? string.Empty,
            "Modrinth",
            hit.Downloads,
            hit.IconUrl)
        {
            ModrinthProjectId = hit.ProjectId,
            Slug = hit.Slug
        };

    private static ContentModFile MapContentModFile(ModrinthVersion version)
    {
        var primaryFile = version.Files.FirstOrDefault(file => file.Primary)
                          ?? version.Files.FirstOrDefault();
        var fileName = primaryFile?.Filename ?? version.Name;
        var downloadUrl = primaryFile?.Url ?? string.Empty;
        return new ContentModFile(
            version.Id,
            version.Name,
            fileName,
            downloadUrl,
            version.DatePublished,
            string.Join(", ", version.GameVersions.Take(3)));
    }

    private static string? MapLoaderSearchCategory(string? modLoader)
    {
        if (string.IsNullOrWhiteSpace(modLoader))
        {
            return null;
        }

        var normalized = modLoader.Trim().ToLowerInvariant();
        return normalized switch
        {
            "neoforge" => "neoforge",
            "forge" => "forge",
            "fabric" => "fabric",
            "quilt" => "quilt",
            _ => null
        };
    }

    private static string? MapModpackCategoryFacet(string? category)
    {
        if (string.IsNullOrWhiteSpace(category) || category.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return category.Trim().ToLowerInvariant() switch
        {
            "adventure" => "adventure",
            "challenging" => "challenging",
            "combat" => "combat",
            "kitchen sink" => "kitchen-sink",
            "lightweight" => "lightweight",
            "magic" => "magic",
            "multiplayer" => "multiplayer",
            "optimization" => "optimization",
            "quests" => "quests",
            "technology" or "tech" => "technology",
            "economy" => "economy",
            _ => category.Trim().ToLowerInvariant().Replace(' ', '-')
        };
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
                var cached = await JsonSerializer.DeserializeAsync<List<string>>(
                    cacheStream,
                    JsonOptions,
                    cancellationToken);
                if (cached is { Count: > 0 })
                {
                    _modpackCategoryNames = cached;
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
            using var request = CreateRequest(HttpMethod.Get, $"{BaseUrl}/tag/category");
            using var response = await SendMarketplaceAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var tags = await response.Content.ReadFromJsonAsync<List<ModrinthCategoryTag>>(JsonOptions, cancellationToken)
                       ?? [];
            var names = tags
                .Where(tag => tag.ProjectType.Contains("modpack", StringComparer.OrdinalIgnoreCase)
                              || string.Equals(tag.ProjectType.FirstOrDefault(), "modpack", StringComparison.OrdinalIgnoreCase))
                .Select(tag => FormatModrinthCategoryName(tag.Name))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // API returns project_type as a string; tolerate both string and array shapes via ProjectType list.
            if (names.Count == 0)
            {
                names = tags
                    .Where(tag => string.Equals(tag.Header, "categories", StringComparison.OrdinalIgnoreCase)
                                  || string.IsNullOrWhiteSpace(tag.Header))
                    .Select(tag => FormatModrinthCategoryName(tag.Name))
                    .Where(name => !string.IsNullOrWhiteSpace(name)
                                   && !IsLoaderCategoryName(name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            if (names.Count == 0)
            {
                _modpackCategoryNames = FallbackModpackCategories;
                return;
            }

            _modpackCategoryNames = names;
            try
            {
                Directory.CreateDirectory(appDataPaths.ConfigDirectory);
                await using var writeStream = File.Create(cachePath);
                await JsonSerializer.SerializeAsync(writeStream, names, JsonOptions, cancellationToken);
            }
            catch
            {
                // Disk cache is best-effort.
            }
        }
        catch
        {
            _modpackCategoryNames = FallbackModpackCategories;
        }
    }

    private static string FormatModrinthCategoryName(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return string.Empty;
        }

        var parts = slug.Trim().Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts.Select(part =>
            part.Length <= 1
                ? part.ToUpperInvariant()
                : char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }

    private static bool IsLoaderCategoryName(string name) =>
        name.Equals("Fabric", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Forge", StringComparison.OrdinalIgnoreCase)
        || name.Equals("NeoForge", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Quilt", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Modpack", StringComparison.OrdinalIgnoreCase);

    private sealed class ModrinthCategoryTag
    {
        public string Name { get; set; } = string.Empty;

        public string Header { get; set; } = string.Empty;

        [JsonConverter(typeof(ModrinthProjectTypeListConverter))]
        public List<string> ProjectType { get; set; } = [];
    }

    private sealed class ModrinthProjectTypeListConverter : JsonConverter<List<string>>
    {
        public override List<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var value = reader.GetString();
                return string.IsNullOrWhiteSpace(value) ? [] : [value];
            }

            if (reader.TokenType != JsonTokenType.StartArray)
            {
                reader.Skip();
                return [];
            }

            var values = new List<string>();
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (reader.TokenType == JsonTokenType.String)
                {
                    var value = reader.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        values.Add(value);
                    }
                }
            }

            return values;
        }

        public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var item in value)
            {
                writer.WriteStringValue(item);
            }

            writer.WriteEndArray();
        }
    }

    private static Modpack MapModpack(ModrinthSearchHit hit)
    {
        var category = hit.Categories
                           .FirstOrDefault(value =>
                               !string.Equals(value, "fabric", StringComparison.OrdinalIgnoreCase)
                               && !string.Equals(value, "forge", StringComparison.OrdinalIgnoreCase)
                               && !string.Equals(value, "neoforge", StringComparison.OrdinalIgnoreCase)
                               && !string.Equals(value, "quilt", StringComparison.OrdinalIgnoreCase)
                               && !string.Equals(value, "modpack", StringComparison.OrdinalIgnoreCase))
                       ?? "Modpack";

        return new Modpack(
            hit.ProjectId,
            hit.Title,
            hit.Author ?? "Unknown author",
            hit.Description ?? string.Empty,
            hit.Versions.FirstOrDefault() ?? "Unknown",
            category,
            $"https://modrinth.com/modpack/{hit.Slug}",
            hit.Downloads,
            false,
            false)
        {
            Provider = "Modrinth",
            ModrinthProjectId = hit.ProjectId,
            Slug = hit.Slug,
            IconUrl = hit.IconUrl
        };
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "MinePortal/0.1.0");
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

    private sealed class ModrinthSearchResponse
    {
        public List<ModrinthSearchHit> Hits { get; set; } = [];
    }

    private sealed class ModrinthSearchHit
    {
        [JsonPropertyName("project_id")]
        public string ProjectId { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string Slug { get; set; } = string.Empty;

        public string? Author { get; set; }

        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }

        public long Downloads { get; set; }

        public List<string> Versions { get; set; } = [];

        public List<string> Categories { get; set; } = [];
    }

    private sealed class ModrinthProject
    {
        [JsonPropertyName("icon_url")]
        public string? IconUrl { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        public string? Slug { get; set; }
    }

    private sealed class ModrinthVersion
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Changelog { get; set; }

        [JsonPropertyName("date_published")]
        public DateTimeOffset DatePublished { get; set; }

        [JsonPropertyName("game_versions")]
        public List<string> GameVersions { get; set; } = [];

        public List<string> Loaders { get; set; } = [];

        [JsonPropertyName("version_type")]
        public string VersionType { get; set; } = "release";

        public List<ModrinthFile> Files { get; set; } = [];

        public List<ModrinthVersionDependency> Dependencies { get; set; } = [];
    }

    private sealed class ModrinthManagedContentFile
    {
        public string ProjectId { get; set; } = string.Empty;

        public string VersionId { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string Category { get; set; } = nameof(InstanceContentCategory.Mods);
    }

    private sealed class ModrinthVersionDependency
    {
        [JsonPropertyName("version_id")]
        public string? VersionId { get; set; }

        [JsonPropertyName("project_id")]
        public string? ProjectId { get; set; }

        [JsonPropertyName("dependency_type")]
        public string DependencyType { get; set; } = string.Empty;
    }

    private sealed class ModrinthFile
    {
        public string Url { get; set; } = string.Empty;

        public string Filename { get; set; } = string.Empty;

        public bool Primary { get; set; }
    }

    private sealed class ModrinthIndex
    {
        public List<ModrinthIndexFile> Files { get; set; } = [];

        public ModrinthDependencies Dependencies { get; set; } = new();
    }

    private sealed class ModrinthIndexFile
    {
        public string Path { get; set; } = string.Empty;

        public Dictionary<string, string> Hashes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Downloads { get; set; } = [];

        public long FileSize { get; set; }
    }

    private sealed class ModrinthDependencies
    {
        public string? Minecraft { get; set; }

        public string? Forge { get; set; }

        [JsonPropertyName("neoforge")]
        public string? NeoForge { get; set; }

        [JsonPropertyName("fabric-loader")]
        public string? FabricLoader { get; set; }

        [JsonPropertyName("quilt-loader")]
        public string? QuiltLoader { get; set; }
    }
}
