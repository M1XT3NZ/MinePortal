using System.IO.Compression;
using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Instances;

public sealed class InstanceImportExportServiceTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task ExportThenImport_RoundTripsInstanceAndGameFiles()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "source-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "options.txt"), "fov:70");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "source-id",
                "Exported Pack",
                InstanceType.CurseForge,
                "1.21.1",
                "neoforge-21.1.1",
                null,
                DateTimeOffset.UtcNow,
                123,
                true,
                true)
            {
                GameDirectory = gameDirectory,
                JavaExecutablePath = @"C:\Java\bin\java.exe",
                CurseForgeProjectId = 10,
                CurseForgeFileId = 20,
                CurseForgeSlug = "exported-pack",
                CurseForgeManifestName = "Exported Pack",
                CurseForgeRequiredFileCount = 3
            });

        var archivePath = Path.Combine(_tempDirectory, "pack.mineportal.zip");
        await importExport.ExportAsync(source, archivePath);

        var imported = await importExport.ImportAsync(archivePath);

        Assert.NotEqual(source.Id, imported.Id);
        Assert.Equal("Exported Pack (2)", imported.Name);
        Assert.Equal(source.MinecraftVersion, imported.MinecraftVersion);
        Assert.Equal(source.CurseForgeProjectId, imported.CurseForgeProjectId);
        Assert.Equal(string.Empty, imported.JavaExecutablePath);
        Assert.False(imported.HasUpdate);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "example.jar")));
        Assert.Equal("fov:70", await File.ReadAllTextAsync(Path.Combine(imported.GameDirectory, "options.txt")));
    }

    [Fact]
    public async Task ExportPlainGameDirectory_ContainsMinecraftFolderWithoutInstanceJson()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "plain-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "plain-id",
                "Plain Export",
                InstanceType.Vanilla,
                "1.21.1",
                null,
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory
            });

        var archivePath = Path.Combine(_tempDirectory, "game-only.zip");
        await importExport.ExportPlainGameDirectoryAsync(source, archivePath);

        using var archive = ZipFile.OpenRead(archivePath);
        Assert.Null(archive.GetEntry("instance.json"));
        Assert.NotNull(archive.GetEntry("minecraft/mods/example.jar"));
    }

    [Fact]
    public async Task ImportFromPrismFolder_CopiesGameFilesAndMetadata()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var prismFolder = Path.Combine(_tempDirectory, "prism-instance");
        Directory.CreateDirectory(Path.Combine(prismFolder, "minecraft", "mods"));
        await File.WriteAllTextAsync(Path.Combine(prismFolder, "minecraft", "mods", "dummy.jar"), "mod-bytes");
        await File.WriteAllTextAsync(
            Path.Combine(prismFolder, "instance.cfg"),
            """
            [General]
            name=Prism Test Pack
            MinMemAlloc=1024
            MaxMemAlloc=8192
            JvmArgs=-Xverify:none
            """);
        await File.WriteAllTextAsync(
            Path.Combine(prismFolder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" },
                { "uid": "net.fabricmc.fabric-loader", "version": "0.16.9" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(prismFolder);

        Assert.Equal("Prism Test Pack", imported.Name);
        Assert.Equal(InstanceType.Fabric, imported.Type);
        Assert.Equal("1.21.1", imported.MinecraftVersion);
        Assert.Equal("0.16.9", imported.ModLoaderVersion);
        Assert.Equal(1024, imported.MinimumRamMb);
        Assert.Equal(8192, imported.MaximumRamMb);
        Assert.Equal("-Xverify:none", imported.JvmArguments);
        Assert.Null(imported.IconPath);
        Assert.Equal(string.Empty, imported.JavaExecutablePath);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "dummy.jar")));
    }

    [Fact]
    public async Task ImportFromPrismFolder_CopiesSharedMetaLibrariesAndVersions()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var prismRoot = Path.Combine(_tempDirectory, "prism-root");
        var instanceFolder = Path.Combine(prismRoot, "instances", "Prism Test Pack");
        Directory.CreateDirectory(Path.Combine(instanceFolder, "minecraft", "mods"));
        Directory.CreateDirectory(Path.Combine(prismRoot, "libraries", "com", "example"));
        Directory.CreateDirectory(Path.Combine(prismRoot, "versions", "1.21.1"));
        Directory.CreateDirectory(Path.Combine(prismRoot, "meta", "net.minecraft"));
        await File.WriteAllTextAsync(Path.Combine(instanceFolder, "minecraft", "mods", "dummy.jar"), "mod-bytes");
        await File.WriteAllTextAsync(Path.Combine(prismRoot, "libraries", "com", "example", "lib.jar"), "lib-bytes");
        await File.WriteAllTextAsync(Path.Combine(prismRoot, "versions", "1.21.1", "1.21.1.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(prismRoot, "meta", "net.minecraft", "1.21.1.json"), "{\"uid\":\"net.minecraft\"}");
        await File.WriteAllTextAsync(
            Path.Combine(instanceFolder, "instance.cfg"),
            """
            [General]
            name=Prism Test Pack
            """);
        await File.WriteAllTextAsync(
            Path.Combine(instanceFolder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(instanceFolder);

        Assert.Equal("lib-bytes", await File.ReadAllTextAsync(Path.Combine(paths.MinecraftDirectory, "libraries", "com", "example", "lib.jar")));
        Assert.Equal("{}", await File.ReadAllTextAsync(Path.Combine(paths.MinecraftDirectory, "versions", "1.21.1", "1.21.1.json")));
        Assert.Contains("net.minecraft", await File.ReadAllTextAsync(Path.Combine(paths.MinecraftDirectory, "meta", "net.minecraft", "1.21.1.json")), StringComparison.Ordinal);
        Assert.Equal("lib-bytes", await File.ReadAllTextAsync(Path.Combine(imported.GameDirectory, "libraries", "com", "example", "lib.jar")));
        Assert.Equal("{}", await File.ReadAllTextAsync(Path.Combine(imported.GameDirectory, "versions", "1.21.1", "1.21.1.json")));
    }

    [Fact]
    public async Task ImportFromPrismInstancesRoot_ImportsAllInstancesAndSharedMeta()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var prismRoot = Path.Combine(_tempDirectory, "prism-bulk");
        Directory.CreateDirectory(Path.Combine(prismRoot, "libraries", "com", "shared"));
        Directory.CreateDirectory(Path.Combine(prismRoot, "meta", "net.minecraft"));
        await File.WriteAllTextAsync(Path.Combine(prismRoot, "libraries", "com", "shared", "core.jar"), "shared-lib");
        await File.WriteAllTextAsync(Path.Combine(prismRoot, "meta", "net.minecraft", "1.20.1.json"), "{}");

        await CreatePrismInstanceAsync(Path.Combine(prismRoot, "instances", "Alpha"), "Alpha", "1.20.1");
        await CreatePrismInstanceAsync(Path.Combine(prismRoot, "instances", "Beta"), "Beta", "1.20.1");

        var imported = await importExport.ImportFromPrismInstancesRootAsync(prismRoot);

        Assert.Equal(2, imported.Count);
        Assert.Contains(imported, instance => instance.Name == "Alpha");
        Assert.Contains(imported, instance => instance.Name == "Beta");
        Assert.Equal("shared-lib", await File.ReadAllTextAsync(Path.Combine(paths.MinecraftDirectory, "libraries", "com", "shared", "core.jar")));
        Assert.All(
            imported,
            instance => Assert.True(File.Exists(Path.Combine(instance.GameDirectory, "libraries", "com", "shared", "core.jar"))));
    }

    [Fact]
    public async Task ExportToPrismFolder_WritesCfgMmcPackAndMinecraftFiles()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "export-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "export-id",
                "Export To Prism",
                InstanceType.Forge,
                "1.20.1",
                "47.3.0",
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory,
                MinimumRamMb = 512,
                MaximumRamMb = 4096,
                JvmArguments = "-XX:+UseG1GC"
            });

        var destinationFolder = Path.Combine(_tempDirectory, "prism-export");
        await importExport.ExportToPrismFolderAsync(source, destinationFolder);

        Assert.True(File.Exists(Path.Combine(destinationFolder, "instance.cfg")));
        Assert.True(File.Exists(Path.Combine(destinationFolder, "mmc-pack.json")));
        Assert.Equal("mod-bytes", await File.ReadAllTextAsync(Path.Combine(destinationFolder, "minecraft", "mods", "example.jar")));

        var cfg = await File.ReadAllTextAsync(Path.Combine(destinationFolder, "instance.cfg"));
        Assert.Contains("name=Export To Prism", cfg, StringComparison.Ordinal);
        Assert.Contains("MinMemAlloc=512", cfg, StringComparison.Ordinal);
        Assert.Contains("MaxMemAlloc=4096", cfg, StringComparison.Ordinal);
        Assert.Contains("JvmArgs=-XX:+UseG1GC", cfg, StringComparison.Ordinal);
        Assert.Contains("MinePortalInstanceType=Forge", cfg, StringComparison.Ordinal);

        var mmcPack = await File.ReadAllTextAsync(Path.Combine(destinationFolder, "mmc-pack.json"));
        Assert.Contains("\"uid\": \"net.minecraft\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"1.20.1\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains("\"uid\": \"net.minecraftforge\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"47.3.0\"", mmcPack, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportToPrismFolder_WritesSharedMetaLibrariesVersionsAndIcon()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        Directory.CreateDirectory(Path.Combine(paths.MinecraftDirectory, "libraries", "com", "shared"));
        Directory.CreateDirectory(Path.Combine(paths.MinecraftDirectory, "versions", "1.20.1"));
        Directory.CreateDirectory(Path.Combine(paths.MinecraftDirectory, "meta", "net.minecraft"));
        await File.WriteAllTextAsync(Path.Combine(paths.MinecraftDirectory, "libraries", "com", "shared", "core.jar"), "shared-lib");
        await File.WriteAllTextAsync(Path.Combine(paths.MinecraftDirectory, "versions", "1.20.1", "1.20.1.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(paths.MinecraftDirectory, "meta", "net.minecraft", "1.20.1.json"), "{\"uid\":\"net.minecraft\"}");

        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "shared-export-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "example.jar"), "mod-bytes");

        Directory.CreateDirectory(paths.IconsDirectory);
        var iconPath = Path.Combine(paths.IconsDirectory, "export-icon.png");
        await File.WriteAllBytesAsync(iconPath, [0x89, 0x50, 0x4E, 0x47]);

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "shared-export-id",
                "Shared Export",
                InstanceType.CurseForge,
                "1.20.1",
                "fabric-loader-0.16.9",
                iconPath,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory,
                CurseForgeProjectId = 12345,
                CurseForgeFileId = 67890,
                CurseForgeSlug = "shared-pack",
                IconUrl = "https://example.com/icon.png"
            });

        var prismRoot = Path.Combine(_tempDirectory, "prism-shared-export");
        var destinationFolder = Path.Combine(prismRoot, "instances", "Shared Export");
        await importExport.ExportToPrismFolderAsync(source, destinationFolder);

        Assert.Equal("shared-lib", await File.ReadAllTextAsync(Path.Combine(prismRoot, "libraries", "com", "shared", "core.jar")));
        Assert.Equal("{}", await File.ReadAllTextAsync(Path.Combine(prismRoot, "versions", "1.20.1", "1.20.1.json")));
        Assert.Contains("net.minecraft", await File.ReadAllTextAsync(Path.Combine(prismRoot, "meta", "net.minecraft", "1.20.1.json")), StringComparison.Ordinal);
        Assert.Equal("shared-lib", await File.ReadAllTextAsync(Path.Combine(destinationFolder, "minecraft", "libraries", "com", "shared", "core.jar")));
        Assert.True(File.Exists(Path.Combine(destinationFolder, "icon.png")));

        var cfg = await File.ReadAllTextAsync(Path.Combine(destinationFolder, "instance.cfg"));
        Assert.Contains("MinePortalInstanceType=CurseForge", cfg, StringComparison.Ordinal);
        Assert.Contains("MinePortalCurseForgeProjectId=12345", cfg, StringComparison.Ordinal);
        Assert.Contains("MinePortalCurseForgeFileId=67890", cfg, StringComparison.Ordinal);
        Assert.Contains("MinePortalCurseForgeSlug=shared-pack", cfg, StringComparison.Ordinal);
        Assert.Contains("MinePortalIconUrl=https://example.com/icon.png", cfg, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportFromPrismFolder_RestoresMinePortalMetadataAndIcon()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var prismFolder = Path.Combine(_tempDirectory, "prism-meta-import");
        Directory.CreateDirectory(Path.Combine(prismFolder, "minecraft", "mods"));
        await File.WriteAllTextAsync(Path.Combine(prismFolder, "minecraft", "mods", "dummy.jar"), "mod-bytes");
        await File.WriteAllBytesAsync(Path.Combine(prismFolder, "icon.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A]);
        await File.WriteAllTextAsync(
            Path.Combine(prismFolder, "instance.cfg"),
            """
            [General]
            name=Meta Pack
            MinePortalInstanceType=Modrinth
            MinePortalModrinthProjectId=AaBbCcDd
            MinePortalModrinthVersionId=VvWwXxYy
            MinePortalModrinthSlug=meta-pack
            MinePortalIconUrl=https://cdn.example.com/meta.png
            """);
        await File.WriteAllTextAsync(
            Path.Combine(prismFolder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" },
                { "uid": "net.fabricmc.fabric-loader", "version": "0.16.9" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(prismFolder);

        Assert.Equal(InstanceType.Modrinth, imported.Type);
        Assert.Equal("AaBbCcDd", imported.ModrinthProjectId);
        Assert.Equal("VvWwXxYy", imported.ModrinthVersionId);
        Assert.Equal("meta-pack", imported.ModrinthSlug);
        Assert.Equal("https://cdn.example.com/meta.png", imported.IconUrl);
        Assert.False(string.IsNullOrWhiteSpace(imported.IconPath));
        Assert.True(File.Exists(imported.IconPath!));
        Assert.Equal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A], await File.ReadAllBytesAsync(imported.IconPath!));
    }

    [Fact]
    public async Task ImportFromPrismFolder_RejectsMissingPrismManifest()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "incomplete");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), "name=Missing Pack");

        await Assert.ThrowsAsync<InvalidDataException>(() => importExport.ImportFromPrismFolderAsync(folder));
    }

    [Fact]
    public async Task ImportFromPrismFolder_ReadsJavaPathAndDedupesName()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "existing",
                "Shared Name",
                InstanceType.Vanilla,
                "1.20.1",
                null,
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = Path.Combine(_tempDirectory, "existing-game")
            });

        var importExport = CreateImportExport(instanceService, paths);
        var folder = Path.Combine(_tempDirectory, "prism-java");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(
            Path.Combine(folder, "instance.cfg"),
            """
            [General]
            name=Shared Name
            JavaPath=C:\Java\bin\java.exe
            """);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal("Shared Name (2)", imported.Name);
        Assert.Equal(@"C:\Java\bin\java.exe", imported.JavaExecutablePath);
    }

    [Theory]
    [InlineData("JavaPathOverride", @"D:\jdk\bin\java.exe")]
    [InlineData("JavaExecutable", @"E:\runtime\bin\java.exe")]
    [InlineData("Java", @"F:\jre\bin\java.exe")]
    public async Task ImportFromPrismFolder_ReadsAlternateJavaPathKeys(string key, string javaPath)
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, $"java-{key}");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(
            Path.Combine(folder, "instance.cfg"),
            $"""
            [General]
            name=Java Key Test
            {key}={javaPath}
            """);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(javaPath, imported.JavaExecutablePath);
    }

    [Fact]
    public async Task ImportFromPrismFolder_DeduplicatesNameWithSequentialSuffix()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        foreach (var name in new[] { "Pack", "Pack (2)" })
        {
            await instanceService.RegisterImportedInstanceAsync(
                new MinecraftInstance(
                    Guid.NewGuid().ToString("N"),
                    name,
                    InstanceType.Vanilla,
                    "1.20.1",
                    null,
                    null,
                    null,
                    0,
                    true,
                    false)
                {
                    GameDirectory = Path.Combine(_tempDirectory, name.Replace(' ', '-'))
                });
        }

        var importExport = CreateImportExport(instanceService, paths);
        var folder = Path.Combine(_tempDirectory, "dedupe-third");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), "name=Pack");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal("Pack (3)", imported.Name);
    }

    [Fact]
    public async Task ImportFromPrismFolder_MapsPrismManagedCurseForgeMetadata()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "prism-managed-cf");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(
            Path.Combine(folder, "instance.cfg"),
            """
            [General]
            name=Managed CF Pack
            ManagedPackType=flame
            ManagedPackID=424242
            ManagedPackVersionID=9001
            ManagedPackName=managed-cf-slug
            """);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" },
                { "uid": "net.fabricmc.fabric-loader", "version": "0.16.9" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(InstanceType.CurseForge, imported.Type);
        Assert.Equal(424242, imported.CurseForgeProjectId);
        Assert.Equal(9001, imported.CurseForgeFileId);
        Assert.Equal("managed-cf-slug", imported.CurseForgeSlug);
    }

    [Fact]
    public async Task ImportFromPrismFolder_MapsPrismManagedModrinthMetadata()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "prism-managed-mr");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(
            Path.Combine(folder, "instance.cfg"),
            """
            [General]
            name=Managed MR Pack
            ManagedPackType=modrinth
            ManagedPackID=abc123project
            ManagedPackVersionID=ver456
            ManagedPackName=managed-mr-slug
            """);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(InstanceType.Modrinth, imported.Type);
        Assert.Equal("abc123project", imported.ModrinthProjectId);
        Assert.Equal("ver456", imported.ModrinthVersionId);
        Assert.Equal("managed-mr-slug", imported.ModrinthSlug);
    }

    [Fact]
    public async Task ExportThenImportPrismFolder_RoundTripsCurseForgeMetadata()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var gameDirectory = Path.Combine(_tempDirectory, "cf-roundtrip-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "pack.jar"), "mod");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "cf-roundtrip-id",
                "CF Roundtrip",
                InstanceType.CurseForge,
                "1.20.1",
                "fabric-loader-0.16.9",
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory,
                CurseForgeProjectId = 777,
                CurseForgeFileId = 888,
                CurseForgeSlug = "cf-roundtrip",
                IconUrl = "https://cdn.example.com/cf.png"
            });

        var prismFolder = Path.Combine(_tempDirectory, "cf-prism-export");
        await importExport.ExportToPrismFolderAsync(source, prismFolder);

        var reimported = await importExport.ImportFromPrismFolderAsync(prismFolder);

        Assert.Equal(InstanceType.CurseForge, reimported.Type);
        Assert.Equal(777, reimported.CurseForgeProjectId);
        Assert.Equal(888, reimported.CurseForgeFileId);
        Assert.Equal("cf-roundtrip", reimported.CurseForgeSlug);
        Assert.Equal("https://cdn.example.com/cf.png", reimported.IconUrl);
    }

    [Fact]
    public async Task ImportFromPrismFolder_BackfillsIconFromIconUrlWhenNoIconFile()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var cachedIconPath = Path.Combine(paths.IconsDirectory, "cached-from-url.png");
        Directory.CreateDirectory(paths.IconsDirectory);
        await File.WriteAllBytesAsync(cachedIconPath, [0x01, 0x02, 0x03]);

        var iconCache = new TestIconCacheService(_ => cachedIconPath);
        var importExport = CreateImportExport(
            new InstanceService(new JsonFileStore(), paths),
            paths,
            iconCache);

        var folder = Path.Combine(_tempDirectory, "icon-url-only");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(
            Path.Combine(folder, "instance.cfg"),
            """
            [General]
            name=Icon Url Pack
            MinePortalIconUrl=https://cdn.example.com/icon.png
            """);
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(cachedIconPath, imported.IconPath);
    }

    [Fact]
    public async Task ImportFromPrismFolder_CleansUpAndThrowsOnPartialSharedCopyFailure()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);

        var prismRoot = Path.Combine(_tempDirectory, "prism-partial-fail");
        var instanceFolder = Path.Combine(prismRoot, "instances", "Blocked Shared");
        Directory.CreateDirectory(Path.Combine(instanceFolder, "minecraft", "mods"));
        Directory.CreateDirectory(Path.Combine(prismRoot, "libraries", "blocked"));
        await File.WriteAllTextAsync(Path.Combine(instanceFolder, "minecraft", "mods", "a.jar"), "mod");
        await File.WriteAllTextAsync(Path.Combine(prismRoot, "libraries", "blocked", "lib.jar"), "shared-src");
        await File.WriteAllTextAsync(
            Path.Combine(instanceFolder, "instance.cfg"),
            """
            [General]
            name=Blocked Shared
            """);
        await File.WriteAllTextAsync(
            Path.Combine(instanceFolder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" }
              ]
            }
            """);

        var blockedTarget = Path.Combine(paths.MinecraftDirectory, "libraries", "blocked", "lib.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(blockedTarget)!);
        await File.WriteAllTextAsync(blockedTarget, "existing-dest");
        File.SetAttributes(blockedTarget, FileAttributes.ReadOnly);

        try
        {
            var exception = await Assert.ThrowsAsync<InvalidDataException>(
                () => importExport.ImportFromPrismFolderAsync(instanceFolder));
            Assert.Contains("Partial Prism shared-asset copy failed", exception.Message, StringComparison.Ordinal);
            Assert.Empty(await instanceService.GetInstancesAsync());
            Assert.False(Directory.EnumerateDirectories(paths.InstancesDirectory).Any());
        }
        finally
        {
            File.SetAttributes(blockedTarget, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task ImportFromPrismFolder_AcceptsDotMinecraftGameDirectory()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "dot-mc");
        Directory.CreateDirectory(Path.Combine(folder, ".minecraft", "mods"));
        await File.WriteAllTextAsync(Path.Combine(folder, ".minecraft", "mods", "a.jar"), "mod");
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), "name=Dot Minecraft");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.20.1" },
                { "uid": "net.neoforged", "version": "21.1.1" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal("Dot Minecraft", imported.Name);
        Assert.Equal(InstanceType.NeoForge, imported.Type);
        Assert.Equal("21.1.1", imported.ModLoaderVersion);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "a.jar")));
    }

    [Fact]
    public async Task ImportFromPrismFolder_MapsUnknownLoaderUidToVanilla()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "unknown-loader");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), "name=Unknown Loader");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" },
                { "uid": "com.example.unknown-loader", "version": "1.0.0" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(InstanceType.Vanilla, imported.Type);
        Assert.Null(imported.ModLoaderVersion);
    }

    [Fact]
    public async Task ImportFromPrismFolder_MapsQuiltLoader()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, "quilt");
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), "name=Quilt Pack");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            """
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" },
                { "uid": "org.quiltmc.quilt-loader", "version": "0.26.0" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(InstanceType.Quilt, imported.Type);
        Assert.Equal("0.26.0", imported.ModLoaderVersion);
    }

    [Fact]
    public async Task ImportAsync_PlainGameZip_WithoutInstanceJson()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var staging = Path.Combine(_tempDirectory, "plain-stage");
        Directory.CreateDirectory(Path.Combine(staging, "mods"));
        await File.WriteAllTextAsync(Path.Combine(staging, "mods", "plain.jar"), "plain-mod");
        await File.WriteAllTextAsync(Path.Combine(staging, "options.txt"), "fov:70");
        var archivePath = Path.Combine(_tempDirectory, "plain-game.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(staging, archivePath);

        var imported = await importExport.ImportAsync(archivePath);

        Assert.Equal("plain-game", imported.Name);
        Assert.Equal("unknown", imported.MinecraftVersion);
        Assert.Equal(InstanceType.Vanilla, imported.Type);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "plain.jar")));
    }

    [Fact]
    public async Task ImportFromPrismInstancesRoot_AcceptsInstancesFolderDirectly()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var instancesRoot = Path.Combine(_tempDirectory, "instances-only");
        await CreatePrismInstanceAsync(Path.Combine(instancesRoot, "One"), "One", "1.20.1");
        await CreatePrismInstanceAsync(Path.Combine(instancesRoot, "Two"), "Two", "1.20.1");

        var imported = await importExport.ImportFromPrismInstancesRootAsync(instancesRoot);

        Assert.Equal(2, imported.Count);
    }

    [Fact]
    public async Task ExportAsync_WritesFormatVersion2()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);
        var gameDirectory = Path.Combine(_tempDirectory, "v2-game");
        Directory.CreateDirectory(Path.Combine(gameDirectory, "mods"));
        await File.WriteAllTextAsync(Path.Combine(gameDirectory, "mods", "a.jar"), "mod");

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                "v2-id",
                "V2 Pack",
                InstanceType.Vanilla,
                "1.21.1",
                null,
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory
            });

        var archivePath = Path.Combine(_tempDirectory, "v2.mineportal.zip");
        await importExport.ExportAsync(source, archivePath);

        using var archive = ZipFile.OpenRead(archivePath);
        await using var stream = archive.GetEntry("instance.json")!.Open();
        using var reader = new StreamReader(stream);
        var json = await reader.ReadToEndAsync();
        Assert.Contains("\"formatVersion\": 2", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportAsync_MigratesFormatVersion1ToCurrent()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var staging = Path.Combine(_tempDirectory, "v1-stage");
        Directory.CreateDirectory(Path.Combine(staging, "minecraft", "mods"));
        await File.WriteAllTextAsync(Path.Combine(staging, "minecraft", "mods", "legacy.jar"), "legacy");
        await File.WriteAllTextAsync(
            Path.Combine(staging, "instance.json"),
            """
            {
              "formatVersion": 1,
              "instance": {
                "id": "legacy-id",
                "name": "Legacy Pack",
                "type": "Vanilla",
                "minecraftVersion": "1.20.1",
                "modLoaderVersion": null,
                "iconPath": null,
                "lastPlayed": null,
                "sizeBytes": 0,
                "isInstalled": true,
                "hasUpdate": false,
                "gameDirectory": "ignored"
              }
            }
            """);
        var archivePath = Path.Combine(_tempDirectory, "legacy.mineportal.zip");
        ZipFile.CreateFromDirectory(staging, archivePath);

        var imported = await importExport.ImportAsync(archivePath);

        Assert.Equal("Legacy Pack", imported.Name);
        Assert.Equal("1.20.1", imported.MinecraftVersion);
        Assert.True(File.Exists(Path.Combine(imported.GameDirectory, "mods", "legacy.jar")));
    }

    [Fact]
    public async Task ImportAsync_RejectsUnsupportedFormatVersion()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var staging = Path.Combine(_tempDirectory, "v99-stage");
        Directory.CreateDirectory(Path.Combine(staging, "minecraft"));
        await File.WriteAllTextAsync(
            Path.Combine(staging, "instance.json"),
            """
            {
              "formatVersion": 99,
              "instance": {
                "id": "x",
                "name": "Future",
                "type": "Vanilla",
                "minecraftVersion": "1.21.1",
                "sizeBytes": 0,
                "isInstalled": true,
                "hasUpdate": false
              }
            }
            """);
        var archivePath = Path.Combine(_tempDirectory, "future.zip");
        ZipFile.CreateFromDirectory(staging, archivePath);

        await Assert.ThrowsAsync<InvalidDataException>(() => importExport.ImportAsync(archivePath));
    }

    [Theory]
    [InlineData("net.fabricmc.fabric-loader", "0.16.9", InstanceType.Fabric)]
    [InlineData("net.minecraftforge", "47.3.0", InstanceType.Forge)]
    [InlineData("org.quiltmc.quilt-loader", "0.26.0", InstanceType.Quilt)]
    [InlineData("net.neoforged", "21.1.1", InstanceType.NeoForge)]
    public async Task ImportFromPrismFolder_MapsLoaderMetadata(
        string loaderUid,
        string loaderVersion,
        InstanceType expectedType)
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var folder = Path.Combine(_tempDirectory, expectedType.ToString());
        Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
        await File.WriteAllTextAsync(Path.Combine(folder, "instance.cfg"), $"name={expectedType} Pack");
        await File.WriteAllTextAsync(
            Path.Combine(folder, "mmc-pack.json"),
            $$"""
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "1.21.1" },
                { "uid": "{{loaderUid}}", "version": "{{loaderVersion}}" }
              ]
            }
            """);

        var imported = await importExport.ImportFromPrismFolderAsync(folder);

        Assert.Equal(expectedType, imported.Type);
        Assert.Equal(loaderVersion, imported.ModLoaderVersion);
        Assert.Equal("1.21.1", imported.MinecraftVersion);
    }

    [Theory]
    [InlineData(InstanceType.Fabric, "0.16.9", "net.fabricmc.fabric-loader")]
    [InlineData(InstanceType.Forge, "47.3.0", "net.minecraftforge")]
    [InlineData(InstanceType.Quilt, "0.26.0", "org.quiltmc.quilt-loader")]
    [InlineData(InstanceType.NeoForge, "21.1.1", "net.neoforged")]
    public async Task ExportToPrismFolder_WritesLoaderMetadata(
        InstanceType type,
        string loaderVersion,
        string expectedUid)
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var instanceService = new InstanceService(new JsonFileStore(), paths);
        var importExport = CreateImportExport(instanceService, paths);
        var gameDirectory = Path.Combine(_tempDirectory, $"{type}-game");
        Directory.CreateDirectory(gameDirectory);

        var source = await instanceService.RegisterImportedInstanceAsync(
            new MinecraftInstance(
                $"{type}-id",
                $"{type} Export",
                type,
                "1.21.1",
                loaderVersion,
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = gameDirectory
            });

        var destinationFolder = Path.Combine(_tempDirectory, $"{type}-prism");
        await importExport.ExportToPrismFolderAsync(source, destinationFolder);

        var mmcPack = await File.ReadAllTextAsync(Path.Combine(destinationFolder, "mmc-pack.json"));
        Assert.Contains($"\"uid\": \"{expectedUid}\"", mmcPack, StringComparison.Ordinal);
        Assert.Contains($"\"version\": \"{loaderVersion}\"", mmcPack, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportAsync_RejectsMissingSchema()
    {
        var paths = new TestAppDataPaths(_tempDirectory);
        var importExport = CreateImportExport(new InstanceService(new JsonFileStore(), paths), paths);
        var archivePath = Path.Combine(_tempDirectory, "bad.zip");
        Directory.CreateDirectory(_tempDirectory);
        System.IO.Compression.ZipFile.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(_tempDirectory, "empty")).FullName,
            archivePath);

        await Assert.ThrowsAsync<InvalidDataException>(() => importExport.ImportAsync(archivePath));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static InstanceImportExportService CreateImportExport(
        IInstanceService instanceService,
        TestAppDataPaths paths,
        IInstanceIconCacheService? iconCacheService = null) =>
        new(
            instanceService,
            paths,
            new TestSettingsService(paths.MinecraftDirectory),
            iconCacheService ?? new NoOpIconCacheService());

    private static async Task CreatePrismInstanceAsync(string folderPath, string name, string minecraftVersion)
    {
        Directory.CreateDirectory(Path.Combine(folderPath, "minecraft", "mods"));
        await File.WriteAllTextAsync(Path.Combine(folderPath, "minecraft", "mods", $"{name}.jar"), name);
        await File.WriteAllTextAsync(
            Path.Combine(folderPath, "instance.cfg"),
            $"""
            [General]
            name={name}
            """);
        await File.WriteAllTextAsync(
            Path.Combine(folderPath, "mmc-pack.json"),
            $$"""
            {
              "formatVersion": 1,
              "components": [
                { "uid": "net.minecraft", "version": "{{minecraftVersion}}" }
              ]
            }
            """);
    }

    private sealed class TestSettingsService(string minecraftDirectory) : ISettingsService
    {
        public Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LauncherSettings
            {
                SchemaVersion = 1,
                MinecraftDirectory = minecraftDirectory,
                Theme = "Dark"
            });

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

    private sealed class NoOpIconCacheService : IInstanceIconCacheService
    {
        public Task<string?> EnsureCachedAsync(
            string instanceId,
            string? iconUrl,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
    }

    private sealed class TestIconCacheService(Func<string, string?> resolve) : IInstanceIconCacheService
    {
        public Task<string?> EnsureCachedAsync(
            string instanceId,
            string? iconUrl,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(resolve(instanceId));
    }
}
