using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Content;

public sealed class CurseForgeUpdateServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        "MinePortal.Tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task CheckForUpdatesAsync_SetsHasUpdateWhenNewerCompatibleReleaseExists()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "update-release");
        Directory.CreateDirectory(gameDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateCurseForgeInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            100,
            10,
            "pack",
            "Pack",
            1);

        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/mods/100/files", StringComparison.Ordinal))
            {
                return CfListResponse(new object[]
                {
                    new
                    {
                        id = 11,
                        displayName = "Newer release",
                        fileName = "pack-11.zip",
                        fileDate = DateTimeOffset.UtcNow,
                        releaseType = 1,
                        gameVersions = new[] { "1.21.1", "NeoForge" }
                    },
                    new
                    {
                        id = 10,
                        displayName = "Current release",
                        fileName = "pack-10.zip",
                        fileDate = DateTimeOffset.UtcNow.AddDays(-7),
                        releaseType = 1,
                        gameVersions = new[] { "1.21.1", "NeoForge" }
                    }
                });
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var updated = await service.CheckForUpdatesAsync(instance);

        Assert.True(updated.HasUpdate);
        Assert.Equal(10, updated.CurseForgeFileId);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_IgnoresNewerBetaForHasUpdate()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "ignore-beta");
        Directory.CreateDirectory(gameDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateCurseForgeInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Stable Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            100,
            10,
            "stable-pack",
            "Stable Pack",
            1);

        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/mods/100/files", StringComparison.Ordinal))
            {
                return CfListResponse(new object[]
                {
                    new
                    {
                        id = 20,
                        displayName = "Newer beta",
                        fileName = "pack-beta.zip",
                        fileDate = DateTimeOffset.UtcNow,
                        releaseType = 2,
                        gameVersions = new[] { "1.21.1", "NeoForge" }
                    },
                    new
                    {
                        id = 10,
                        displayName = "Current release",
                        fileName = "pack-release.zip",
                        fileDate = DateTimeOffset.UtcNow.AddDays(-7),
                        releaseType = 1,
                        gameVersions = new[] { "1.21.1", "NeoForge" }
                    }
                });
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var updated = await service.CheckForUpdatesAsync(instance);

        Assert.False(updated.HasUpdate);
        Assert.Equal(10, updated.CurseForgeFileId);
    }

    [Fact]
    public async Task RepairInstanceAsync_ReappliesOverridesFromPinnedArchive()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "repair-overrides");
        Directory.CreateDirectory(gameDirectory);
        Directory.CreateDirectory(Path.Combine(gameDirectory, "config"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "config", "options.txt"), "stale=true");

        var manifestJson =
            """
            {
              "name": "Repair Pack",
              "minecraft": {
                "version": "1.21.1",
                "modLoaders": [ { "id": "neoforge-21.1.0", "primary": true } ]
              },
              "files": [
                { "projectId": 200, "fileId": 300, "required": true }
              ]
            }
            """;
        await File.WriteAllTextAsync(
            Path.Combine(gameDirectory, "mineportal-curseforge-manifest.json"),
            manifestJson);
        await File.WriteAllTextAsync(
            Path.Combine(gameDirectory, "mineportal-curseforge-files.json"),
            "[]");

        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateCurseForgeInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Repair Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            100,
            10,
            "repair-pack",
            "Repair Pack",
            1);

        var packBytes = CreateModpackZipBytes("fresh=true");
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/mods/100/files/10/download-url", StringComparison.Ordinal)
                || path.Contains("/mods/200/files/300/download-url", StringComparison.Ordinal))
            {
                var target = path.Contains("/mods/100/", StringComparison.Ordinal)
                    ? "https://cdn.example/pack.zip"
                    : "https://cdn.example/demo.jar";
                return CfDataResponse(target);
            }

            if (path.EndsWith("/pack.zip", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(packBytes)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var repaired = await service.RepairInstanceAsync(instance);

        Assert.Equal(10, repaired.CurseForgeFileId);
        Assert.Equal(instance.Id, repaired.Id);
        Assert.Equal("fresh=true", await File.ReadAllTextAsync(Path.Combine(gameDirectory, "config", "options.txt")));
        Assert.True(File.Exists(Path.Combine(gameDirectory, "mods", "demo.jar")));
        Assert.True(File.Exists(Path.Combine(gameDirectory, "mineportal-curseforge-files.json")));
    }

    [Fact]
    public async Task InstallModpackFileAsync_SkipsUnchangedModsAndDeletesRemoved()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "incremental-update");
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);

        var keepJarPath = Path.Combine(modsDirectory, "keep.jar");
        var removeJarPath = Path.Combine(modsDirectory, "remove.jar");
        await File.WriteAllBytesAsync(keepJarPath, Encoding.UTF8.GetBytes("keep-bytes"));
        await File.WriteAllBytesAsync(removeJarPath, Encoding.UTF8.GetBytes("remove-bytes"));
        var keepTimestamp = File.GetLastWriteTimeUtc(keepJarPath);

        await File.WriteAllTextAsync(
            Path.Combine(gameDirectory, "mineportal-curseforge-files.json"),
            """
            [
              { "projectId": 200, "fileId": 300, "fileName": "keep.jar" },
              { "projectId": 201, "fileId": 301, "fileName": "remove.jar" }
            ]
            """);

        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateCurseForgeInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Incremental Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            100,
            10,
            "incremental-pack",
            "Incremental Pack",
            2);

        var packBytes = CreateModpackZipBytes(
            "fresh=true",
            """
            {
              "name": "Incremental Pack",
              "minecraft": {
                "version": "1.21.1",
                "modLoaders": [ { "id": "neoforge-21.1.0", "primary": true } ]
              },
              "files": [
                { "projectId": 200, "fileId": 300, "required": true },
                { "projectId": 202, "fileId": 302, "required": true }
              ]
            }
            """);

        var keepJarDownloads = 0;
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/mods/100/files/11/download-url", StringComparison.Ordinal))
            {
                return CfDataResponse("https://cdn.example/pack.zip");
            }

            if (path.Contains("/mods/200/files/300/download-url", StringComparison.Ordinal))
            {
                keepJarDownloads++;
                return CfDataResponse("https://cdn.example/keep.jar");
            }

            if (path.Contains("/mods/202/files/302/download-url", StringComparison.Ordinal))
            {
                return CfDataResponse("https://cdn.example/new.jar");
            }

            if (path.Contains("/mods/100/files", StringComparison.Ordinal)
                && request.Method == HttpMethod.Get
                && !path.Contains("download-url", StringComparison.Ordinal))
            {
                return CfListResponse(
                [
                    new
                    {
                        id = 11,
                        displayName = "Updated pack",
                        fileName = "pack-11.zip",
                        fileDate = DateTimeOffset.UtcNow,
                        releaseType = 1,
                        gameVersions = new[] { "1.21.1", "NeoForge" }
                    }
                ]);
            }

            if (path.EndsWith("/pack.zip", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(packBytes)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var updated = await service.InstallModpackFileAsync(instance, 11);

        Assert.Equal(11, updated.CurseForgeFileId);
        Assert.Equal(0, keepJarDownloads);
        Assert.True(File.Exists(keepJarPath));
        Assert.Equal(keepTimestamp, File.GetLastWriteTimeUtc(keepJarPath));
        Assert.False(File.Exists(removeJarPath));
        Assert.True(File.Exists(Path.Combine(modsDirectory, "new.jar")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static CurseForgeService CreateService(IInstanceService instanceService, HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.curseforge.com/") };
        var paths = new TestAppDataPaths(Path.Combine(Path.GetTempPath(), "MinePortal.Tests", "unused-cf"));
        return new CurseForgeService(
            httpClient,
            paths,
            instanceService,
            new InstanceIconCacheService(httpClient, paths),
            new NoopDownloadReporter(),
            new TestSettingsService());
    }

    private static HttpResponseMessage CfListResponse(object[] files)
    {
        return JsonResponse(new { data = files });
    }

    private static HttpResponseMessage CfDataResponse(string data)
    {
        return JsonResponse(new { data });
    }

    private static HttpResponseMessage JsonResponse(object payload)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
    }

    private static byte[] CreateModpackZipBytes(string overrideContent, string? manifestJson = null)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifestEntry = archive.CreateEntry("manifest.json");
            using (var writer = new StreamWriter(manifestEntry.Open()))
            {
                writer.Write(
                    manifestJson
                    ?? """
                       {
                         "name": "Repair Pack",
                         "minecraft": {
                           "version": "1.21.1",
                           "modLoaders": [ { "id": "neoforge-21.1.0", "primary": true } ]
                         },
                         "files": [
                           { "projectId": 200, "fileId": 300, "required": true }
                         ]
                       }
                       """);
            }

            var overridesEntry = archive.CreateEntry("overrides/config/options.txt");
            using (var writer = new StreamWriter(overridesEntry.Open()))
            {
                writer.Write(overrideContent);
            }
        }

        return stream.ToArray();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
        : HttpMessageHandler
    {
        private readonly byte[] _demoJar = Encoding.UTF8.GetBytes("jar-bytes");
        private readonly byte[] _newJar = Encoding.UTF8.GetBytes("new-jar-bytes");

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/demo.jar", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(_demoJar)
                });
            }

            if (path.EndsWith("/new.jar", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(_newJar)
                });
            }

            return Task.FromResult(handler(request, cancellationToken));
        }
    }

    private sealed class NoopDownloadReporter : ILauncherDownloadReporter
    {
        public DownloadOperationHandle StartOperation(
            string name,
            string logMessage,
            CancellationToken cancellationToken = default,
            bool persistToHistory = false) =>
            new("op", cancellationToken);

        public void ReportTaskProgress(
            string operationId,
            string name,
            int progressedTasks,
            int totalTasks,
            string logMessage)
        {
        }

        public void ReportByteProgress(string operationId, long progressedBytes, long totalBytes)
        {
        }

        public void CompleteOperation(string operationId, string logMessage)
        {
        }

        public void FailOperation(string operationId, string logMessage)
        {
        }

        public void CancelOperation(string operationId, string logMessage)
        {
        }
    }

    private sealed class TestSettingsService : ISettingsService
    {
        public Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LauncherSettings());

        public Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class TestAppDataPaths(string rootDirectory) : IAppDataPaths
    {
        public string RootDirectory { get; } = rootDirectory;

        public string ConfigDirectory { get; } = Path.Combine(rootDirectory, "config");

        public string InstancesDirectory { get; } = Path.Combine(rootDirectory, "instances");

        public string MinecraftDirectory { get; } = Path.Combine(rootDirectory, "minecraft");

        public string SettingsFilePath { get; } = Path.Combine(rootDirectory, "config", "settings.json");

        public string InstancesFilePath { get; } = Path.Combine(rootDirectory, "instances", "instances.json");

        public string AccountsFilePath { get; } = Path.Combine(rootDirectory, "config", "accounts.json");

        public string DownloadHistoryFilePath { get; } = Path.Combine(rootDirectory, "config", "download-history.json");

        public string IconsDirectory { get; } = Path.Combine(rootDirectory, "cache", "icons");
    }
}
