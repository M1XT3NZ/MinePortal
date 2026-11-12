using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Content;

public sealed class ModrinthUpdateServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        "MinePortal.Tests",
        Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task CheckForUpdatesAsync_SetsHasUpdateWhenNewerCompatibleVersionExists()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "instance");
        Directory.CreateDirectory(gameDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateModrinthInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Cobblemon",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            "project-1",
            "version-old",
            "cobblemon");

        var handler = new StubHandler((request, _) =>
        {
            Assert.Contains("/project/project-1/version", request.RequestUri!.AbsoluteUri, StringComparison.Ordinal);
            return JsonResponse(new object[]
            {
                new
                {
                    id = "version-new",
                    name = "Newer",
                    date_published = DateTimeOffset.UtcNow,
                    game_versions = new[] { "1.21.1" },
                    loaders = new[] { "neoforge" },
                    files = Array.Empty<object>()
                },
                new
                {
                    id = "version-old",
                    name = "Current",
                    date_published = DateTimeOffset.UtcNow.AddDays(-7),
                    game_versions = new[] { "1.21.1" },
                    loaders = new[] { "neoforge" },
                    files = Array.Empty<object>()
                }
            });
        });

        var service = CreateService(instanceService, handler);
        var updated = await service.CheckForUpdatesAsync(instance);

        Assert.True(updated.HasUpdate);
        Assert.Equal("version-old", updated.ModrinthVersionId);
    }

    [Fact]
    public async Task InstallUpdateAsync_WhenAlreadyCurrent_ClearsHasUpdateWithoutDownloading()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "current");
        Directory.CreateDirectory(gameDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateModrinthInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Current Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            "project-2",
            "version-current",
            "current-pack");
        instance = await instanceService.SetInstanceUpdateStateAsync(instance.Id, true);

        var downloads = 0;
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.Contains("/version", StringComparison.Ordinal)
                && !request.RequestUri.AbsolutePath.Contains("/version/", StringComparison.Ordinal))
            {
                return JsonResponse(new object[]
                {
                    new
                    {
                        id = "version-current",
                        name = "Current",
                        date_published = DateTimeOffset.UtcNow,
                        game_versions = new[] { "1.21.1" },
                        loaders = new[] { "neoforge" },
                        files = Array.Empty<object>()
                    }
                });
            }

            downloads++;
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var updated = await service.InstallUpdateAsync(instance);

        Assert.False(updated.HasUpdate);
        Assert.Equal("version-current", updated.ModrinthVersionId);
        Assert.Equal(0, downloads);
    }

    [Fact]
    public async Task RepairInstanceAsync_KeepsPinnedVersionId()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "repair");
        Directory.CreateDirectory(gameDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateModrinthInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Repair Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            "project-3",
            "version-pinned",
            "repair-pack");

        var mrpackBytes = CreateMinimalMrpackBytes();
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/version/version-pinned", StringComparison.Ordinal))
            {
                return JsonResponse(new
                {
                    id = "version-pinned",
                    name = "Pinned",
                    date_published = DateTimeOffset.UtcNow,
                    game_versions = new[] { "1.21.1" },
                    loaders = new[] { "neoforge" },
                    files = new[]
                    {
                        new
                        {
                            url = "https://cdn.example/pack.mrpack",
                            filename = "pack.mrpack",
                            primary = true
                        }
                    }
                });
            }

            if (path.EndsWith("/pack.mrpack", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(mrpackBytes)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var repaired = await service.RepairInstanceAsync(instance);

        Assert.Equal("version-pinned", repaired.ModrinthVersionId);
        Assert.Equal(instance.Id, repaired.Id);
        Assert.True(File.Exists(Path.Combine(gameDirectory, "mineportal-modrinth-managed-files.json")));
        Assert.True(File.Exists(Path.Combine(gameDirectory, "mods", "demo.jar")));
    }

    [Fact]
    public async Task InstallUpdateAsync_SkipsUnchangedModsAndDeletesRemoved()
    {
        var gameDirectory = Path.Combine(_tempDirectory, "incremental");
        var modsDirectory = Path.Combine(gameDirectory, "mods");
        Directory.CreateDirectory(modsDirectory);

        var keepBytes = Encoding.UTF8.GetBytes("keep-bytes");
        var keepHash = Convert.ToHexString(SHA512.HashData(keepBytes));
        var keepPath = Path.Combine(modsDirectory, "keep.jar");
        var removePath = Path.Combine(modsDirectory, "remove.jar");
        await File.WriteAllBytesAsync(keepPath, keepBytes);
        await File.WriteAllBytesAsync(removePath, Encoding.UTF8.GetBytes("remove-bytes"));
        var keepTimestamp = File.GetLastWriteTimeUtc(keepPath);

        await File.WriteAllTextAsync(
            Path.Combine(gameDirectory, "mineportal-modrinth-managed-files.json"),
            """
            [ "mods/keep.jar", "mods/remove.jar" ]
            """);

        var newBytes = Encoding.UTF8.GetBytes("new-jar-bytes");
        var newHash = Convert.ToHexString(SHA512.HashData(newBytes));

        var instanceService = new InstanceService(new JsonFileStore(), new TestAppDataPaths(_tempDirectory));
        var instance = await instanceService.CreateModrinthInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = "Incremental Pack",
                MinecraftVersion = "1.21.1",
                GameDirectory = gameDirectory
            },
            "neoforge-21.1.0",
            "project-inc",
            "version-old",
            "incremental-pack");

        var mrpackBytes = CreateMrpackBytes(
            $$"""
              {
                "files": [
                  {
                    "path": "mods/keep.jar",
                    "hashes": { "sha512": "{{keepHash}}" },
                    "downloads": [ "https://cdn.example/keep.jar" ],
                    "fileSize": {{keepBytes.Length}}
                  },
                  {
                    "path": "mods/new.jar",
                    "hashes": { "sha512": "{{newHash}}" },
                    "downloads": [ "https://cdn.example/new.jar" ],
                    "fileSize": {{newBytes.Length}}
                  }
                ],
                "dependencies": {
                  "minecraft": "1.21.1",
                  "neoforge": "21.1.0"
                }
              }
              """);

        var keepJarDownloads = 0;
        var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/project/project-inc/version", StringComparison.Ordinal))
            {
                return JsonResponse(new object[]
                {
                    new
                    {
                        id = "version-new",
                        name = "Newer",
                        date_published = DateTimeOffset.UtcNow,
                        game_versions = new[] { "1.21.1" },
                        loaders = new[] { "neoforge" },
                        files = new[]
                        {
                            new
                            {
                                url = "https://cdn.example/pack.mrpack",
                                filename = "pack.mrpack",
                                primary = true
                            }
                        }
                    }
                });
            }

            if (path.Contains("/version/version-new", StringComparison.Ordinal))
            {
                return JsonResponse(new
                {
                    id = "version-new",
                    name = "Newer",
                    date_published = DateTimeOffset.UtcNow,
                    game_versions = new[] { "1.21.1" },
                    loaders = new[] { "neoforge" },
                    files = new[]
                    {
                        new
                        {
                            url = "https://cdn.example/pack.mrpack",
                            filename = "pack.mrpack",
                            primary = true
                        }
                    }
                });
            }

            if (path.EndsWith("/pack.mrpack", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(mrpackBytes)
                };
            }

            if (path.EndsWith("/keep.jar", StringComparison.Ordinal))
            {
                keepJarDownloads++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(keepBytes)
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var service = CreateService(instanceService, handler);
        var updated = await service.InstallUpdateAsync(instance);

        Assert.Equal("version-new", updated.ModrinthVersionId);
        Assert.Equal(0, keepJarDownloads);
        Assert.True(File.Exists(keepPath));
        Assert.Equal(keepTimestamp, File.GetLastWriteTimeUtc(keepPath));
        Assert.False(File.Exists(removePath));
        Assert.True(File.Exists(Path.Combine(modsDirectory, "new.jar")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static ModrinthService CreateService(IInstanceService instanceService, HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://api.modrinth.com/") };
        var paths = new TestAppDataPaths(Path.Combine(Path.GetTempPath(), "MinePortal.Tests", "unused"));
        return new ModrinthService(
            httpClient,
            instanceService,
            new InstanceIconCacheService(httpClient, paths),
            new NoopDownloadReporter(),
            paths,
            new TestSettingsService());
    }

    private static HttpResponseMessage JsonResponse(object payload)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
    }

    private static byte[] CreateMinimalMrpackBytes() =>
        CreateMrpackBytes(
            """
            {
              "files": [
                {
                  "path": "mods/demo.jar",
                  "downloads": [ "https://cdn.example/demo.jar" ]
                }
              ],
              "dependencies": {
                "minecraft": "1.21.1",
                "neoforge": "21.1.0"
              }
            }
            """);

    private static byte[] CreateMrpackBytes(string indexJson)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var indexEntry = archive.CreateEntry("modrinth.index.json");
            using (var writer = new StreamWriter(indexEntry.Open()))
            {
                writer.Write(indexJson);
            }

            var overridesEntry = archive.CreateEntry("overrides/options.txt");
            using (var writer = new StreamWriter(overridesEntry.Open()))
            {
                writer.Write("demo=true");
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
