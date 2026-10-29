using System.IO.Compression;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class ModrinthService(
    HttpClient httpClient,
    IInstanceService instanceService,
    ILauncherDownloadReporter downloadReporter,
    IAppDataPaths appDataPaths) : IModrinthService
{
    private const string BaseUrl = "https://api.modrinth.com/v2";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<IReadOnlyList<Modpack>> SearchModpacksAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        var facets = JsonSerializer.Serialize(new[] { new[] { "project_type:modpack" } });
        var uri = $"{BaseUrl}/search?limit=25&index=relevance&facets={Uri.EscapeDataString(facets)}";
        if (!string.IsNullOrWhiteSpace(query))
        {
            uri += $"&query={Uri.EscapeDataString(query.Trim())}";
        }

        using var request = CreateRequest(HttpMethod.Get, uri);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ModrinthSearchResponse>(JsonOptions, cancellationToken)
                      ?? new ModrinthSearchResponse();

        return payload.Hits
            .Select(MapModpack)
            .ToList();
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
        using var response = await httpClient.SendAsync(request, cancellationToken);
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

            var index = await ExtractMrpackAsync(archivePath, installRoot, operationId, cancellationToken);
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

    private async Task<ModrinthVersion> GetVersionAsync(string versionId, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, $"{BaseUrl}/version/{Uri.EscapeDataString(versionId)}");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<ModrinthVersion>(JsonOptions, cancellationToken)
               ?? throw new InvalidOperationException("Modrinth version metadata was empty.");
    }

    private async Task<ModrinthIndex> ExtractMrpackAsync(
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
                CopyDirectory(overridesPath, installRoot, cancellationToken);
            }

            var modsDirectory = Path.Combine(installRoot, "mods");
            Directory.CreateDirectory(modsDirectory);
            var files = index.Files.Where(file => file.Path.StartsWith("mods/", StringComparison.OrdinalIgnoreCase)).ToList();
            var completed = 0;
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = Path.Combine(installRoot, file.Path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                var url = file.Downloads.FirstOrDefault();
                if (string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                await DownloadFileAsync(url, destination, operationId, cancellationToken);
                completed++;
                downloadReporter.ReportTaskProgress(
                    operationId,
                    "Download mods",
                    completed,
                    files.Count,
                    $"Downloaded {completed}/{files.Count} mod files.");
            }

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

    private static Modpack MapModpack(ModrinthSearchHit hit)
    {
        return new Modpack(
            hit.ProjectId,
            hit.Title,
            hit.Author ?? "Unknown author",
            hit.Description ?? string.Empty,
            hit.Versions.FirstOrDefault() ?? "Unknown",
            "Modpack",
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

    private sealed class ModrinthSearchResponse
    {
        public List<ModrinthSearchHit> Hits { get; set; } = [];
    }

    private sealed class ModrinthSearchHit
    {
        public string ProjectId { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string Slug { get; set; } = string.Empty;

        public string? Author { get; set; }

        public string? IconUrl { get; set; }

        public long Downloads { get; set; }

        public List<string> Versions { get; set; } = [];
    }

    private sealed class ModrinthVersion
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public DateTimeOffset DatePublished { get; set; }

        public List<string> GameVersions { get; set; } = [];

        public List<ModrinthFile> Files { get; set; } = [];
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

        public List<string> Downloads { get; set; } = [];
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
