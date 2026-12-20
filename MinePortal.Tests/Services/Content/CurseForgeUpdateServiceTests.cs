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

    [Fact]
    public async Task InstallModpackFileAsync_UsesBatchedMetadataAndReplacesCorruptJar()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "batched-metadata");
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "keep.jar"), "keep-bytes");
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "broken.jar"), "truncated");
        await File.WriteAllTextAsync(
            Path.Combine(gameDirectory, "mineportal-curseforge-files.json"),
            """
            [
              { "projectId": 200, "fileId": 300, "fileName": "keep.jar" },
              { "projectId": 201, "fileId": 301, "fileName": "broken.jar" }
            ]
            """);
        var instance = await CreatePackInstanceAsync(gameDirectory);
        var packBytes = CreateModpackZipBytes("fresh=true", ManifestJson((200, 300), (201, 301)));

        var perFileUrlLookups = 0;
        var keepJarDownloads = 0;
        string? batchBody = null;
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/v1/mods/files", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                batchBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return CfListResponse(
                [
                    CfFile(300, 200, "https://cdn.example/keep.jar", "keep-bytes"),
                    CfFile(301, 201, "https://cdn.example/demo.jar", "jar-bytes")
                ]);
            }

            if (path.Contains("/mods/200/", StringComparison.Ordinal)
                || path.Contains("/mods/201/", StringComparison.Ordinal))
            {
                perFileUrlLookups++;
            }

            if (path.EndsWith("/keep.jar", StringComparison.Ordinal))
            {
                keepJarDownloads++;
            }

            return PackResponse(request, packBytes);
        });

        var service = CreateService(new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory)), handler);
        await service.InstallModpackFileAsync(instance, 11);

        Assert.NotNull(batchBody);
        Assert.Contains("300", batchBody);
        Assert.Contains("301", batchBody);
        Assert.Equal(0, perFileUrlLookups);
        Assert.Equal(0, keepJarDownloads);
        Assert.Equal("keep-bytes", await File.ReadAllTextAsync(Path.Combine(modsDirectory, "keep.jar")));
        Assert.False(File.Exists(Path.Combine(modsDirectory, "broken.jar")));
        Assert.Equal("jar-bytes", await File.ReadAllTextAsync(Path.Combine(modsDirectory, "demo.jar")));

        var snapshot = await File.ReadAllTextAsync(Path.Combine(gameDirectory, "mineportal-curseforge-files.json"));
        Assert.Contains(Sha1Hex("jar-bytes"), snapshot, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Sha1Hex("keep-bytes"), snapshot, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InstallModpackFileAsync_FailsWhenDownloadDoesNotMatchPublishedHash()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "hash-mismatch");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mineportal-curseforge-files.json"), "[]");
        var instance = await CreatePackInstanceAsync(gameDirectory);
        var packBytes = CreateModpackZipBytes("fresh=true", ManifestJson((202, 302)));

        var newJarDownloads = 0;
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/v1/mods/files", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                return CfListResponse([CfFile(302, 202, "https://cdn.example/new.jar", "something-else")]);
            }

            return PackResponse(request, packBytes);
        }, onJarServed: name =>
        {
            if (name == "new.jar")
            {
                Interlocked.Increment(ref newJarDownloads);
            }
        });

        var service = CreateService(new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory)), handler);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.InstallModpackFileAsync(instance, 11));

        Assert.Contains("SHA-1", exception.Message);
        Assert.Equal(2, newJarDownloads);
        Assert.False(File.Exists(Path.Combine(gameDirectory, "mods", "new.jar")));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(gameDirectory, "mods"), "*.mineportal-part-*"));
    }

    [Fact]
    public async Task InstallModpackFileAsync_WithoutSnapshot_RecoversModsByFingerprint()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "fingerprint-recovery");
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "current.jar"), "current-bytes");
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "outdated.jar"), "outdated-bytes");
        await File.WriteAllTextAsync(Path.Combine(modsDirectory, "user-added.jar"), "user-bytes");
        var instance = await CreatePackInstanceAsync(gameDirectory);
        var packBytes = CreateModpackZipBytes("fresh=true", ManifestJson((200, 300), (202, 302)));

        var currentJarDownloads = 0;
        string? fingerprintBody = null;
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/v1/fingerprints/432", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                fingerprintBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                return JsonResponse(new
                {
                    data = new
                    {
                        exactMatches = new object[]
                        {
                            // Same file the new manifest pins: reuse it.
                            new { id = 200, file = CfFile(300, 200, "https://cdn.example/current.jar", "current-bytes", Fingerprint("current-bytes")) },
                            // Older file of a project the manifest now pins at 302: prune it.
                            new { id = 202, file = CfFile(290, 202, "https://cdn.example/old.jar", "outdated-bytes", Fingerprint("outdated-bytes")) },
                            // A CurseForge mod the user added that is not part of the pack: leave it.
                            new { id = 999, file = CfFile(5, 999, "https://cdn.example/user.jar", "user-bytes", Fingerprint("user-bytes")) }
                        }
                    }
                });
            }

            if (path.EndsWith("/v1/mods/files", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                return CfListResponse(
                [
                    CfFile(300, 200, "https://cdn.example/current.jar", "current-bytes"),
                    CfFile(302, 202, "https://cdn.example/new.jar", "new-jar-bytes")
                ]);
            }

            if (path.EndsWith("/current.jar", StringComparison.Ordinal))
            {
                currentJarDownloads++;
            }

            return PackResponse(request, packBytes);
        });

        var service = CreateService(new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory)), handler);
        await service.InstallModpackFileAsync(instance, 11);

        Assert.NotNull(fingerprintBody);
        Assert.Contains(Fingerprint("current-bytes").ToString(), fingerprintBody);
        Assert.Equal(0, currentJarDownloads);
        Assert.Equal("current-bytes", await File.ReadAllTextAsync(Path.Combine(modsDirectory, "current.jar")));
        Assert.False(File.Exists(Path.Combine(modsDirectory, "outdated.jar")));
        Assert.True(File.Exists(Path.Combine(modsDirectory, "user-added.jar")));
        Assert.Equal("new-jar-bytes", await File.ReadAllTextAsync(Path.Combine(modsDirectory, "new.jar")));

        var snapshot = await File.ReadAllTextAsync(Path.Combine(gameDirectory, "mineportal-curseforge-files.json"));
        Assert.Contains("current.jar", snapshot);
        Assert.DoesNotContain("user-added.jar", snapshot);
    }

    private async Task<MinecraftInstance> CreatePackInstanceAsync(string gameDirectory)
    {
        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        return await instanceService.CreateCurseForgeInstanceAsync(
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
            2);
    }

    // Serves the pack archive (project 100, file 11) and its version list; 404 for anything else.
    private static HttpResponseMessage PackResponse(HttpRequestMessage request, byte[] packBytes)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.Contains("/mods/100/files/11/download-url", StringComparison.Ordinal))
        {
            return CfDataResponse("https://cdn.example/pack.zip");
        }

        if (path.EndsWith("/mods/100/files", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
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
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(packBytes) };
        }

        if (path.EndsWith(".jar", StringComparison.Ordinal) && path.StartsWith("/", StringComparison.Ordinal)
            && request.RequestUri.Host == "cdn.example")
        {
            var name = Path.GetFileNameWithoutExtension(path);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.UTF8.GetBytes($"{name}-bytes"))
            };
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static string ManifestJson(params (int ProjectId, int FileId)[] files)
    {
        return JsonSerializer.Serialize(new
        {
            name = "Pack",
            minecraft = new
            {
                version = "1.21.1",
                modLoaders = new[] { new { id = "neoforge-21.1.0", primary = true } }
            },
            files = files.Select(file => new { projectId = file.ProjectId, fileId = file.FileId, required = true })
        });
    }

    private static object CfFile(int id, int modId, string downloadUrl, string content, uint fingerprint = 0)
    {
        return new
        {
            id,
            modId,
            fileName = Path.GetFileName(new Uri(downloadUrl).LocalPath),
            downloadUrl,
            fileLength = (long)Encoding.UTF8.GetByteCount(content),
            fileFingerprint = (long)fingerprint,
            hashes = new[] { new { value = Sha1Hex(content), algo = 1 } }
        };
    }

    private static string Sha1Hex(string content) =>
        Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();

    private static uint Fingerprint(string content) => CurseForgeFingerprint.Compute(Encoding.UTF8.GetBytes(content));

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

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler,
        Action<string>? onJarServed = null)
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
                onJarServed?.Invoke("demo.jar");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(_demoJar)
                });
            }

            if (path.EndsWith("/new.jar", StringComparison.Ordinal))
            {
                onJarServed?.Invoke("new.jar");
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
