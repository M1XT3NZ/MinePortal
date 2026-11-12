using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using MinePortal.Helpers;
using MinePortal.Services.Abstractions.Instances;

namespace MinePortal.Services.Instances;

public sealed class InstanceImportExportService(
    IInstanceService instanceService,
    IAppDataPaths appDataPaths,
    ISettingsService settingsService,
    IInstanceIconCacheService iconCacheService) : IInstanceImportExportService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly Dictionary<string, InstanceType> KnownModLoaderUids =
        new(StringComparer.Ordinal)
        {
            ["net.fabricmc.fabric-loader"] = InstanceType.Fabric,
            ["net.minecraftforge"] = InstanceType.Forge,
            ["net.neoforged"] = InstanceType.NeoForge,
            ["org.quiltmc.quilt-loader"] = InstanceType.Quilt
        };

    private static readonly Dictionary<InstanceType, string> ModLoaderUidByInstanceType =
        new()
        {
            [InstanceType.Fabric] = "net.fabricmc.fabric-loader",
            [InstanceType.Forge] = "net.minecraftforge",
            [InstanceType.NeoForge] = "net.neoforged",
            [InstanceType.Quilt] = "org.quiltmc.quilt-loader"
        };

    public async Task ExportAsync(
        MinecraftInstance instance,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("Destination path is required.", nameof(destinationPath));
        }

        if (string.IsNullOrWhiteSpace(instance.GameDirectory) || !Directory.Exists(instance.GameDirectory))
        {
            throw new DirectoryNotFoundException($"The game directory for '{instance.Name}' was not found.");
        }

        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        var temporaryPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp.zip";
        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }

                using var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create);
                var document = new InstanceExportDocument
                {
                    FormatVersion = InstanceExportDocument.CurrentFormatVersion,
                    Instance = instance
                };

                var entry = archive.CreateEntry("instance.json", CompressionLevel.Optimal);
                using (var stream = entry.Open())
                {
                    JsonSerializer.Serialize(stream, document, SerializerOptions);
                }

                AddGameDirectoryEntries(archive, instance.GameDirectory, cancellationToken);
            }, cancellationToken);

            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task ExportPlainGameDirectoryAsync(
        MinecraftInstance instance,
        string destinationPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("Destination path is required.", nameof(destinationPath));
        }

        if (string.IsNullOrWhiteSpace(instance.GameDirectory) || !Directory.Exists(instance.GameDirectory))
        {
            throw new DirectoryNotFoundException($"The game directory for '{instance.Name}' was not found.");
        }

        var destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destinationDirectory))
        {
            Directory.CreateDirectory(destinationDirectory);
        }

        var temporaryPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp.zip";
        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }

                using var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create);
                AddGameDirectoryEntries(archive, instance.GameDirectory, cancellationToken);
            }, cancellationToken);

            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task<MinecraftInstance> ImportAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
        {
            throw new FileNotFoundException("The instance archive was not found.", archivePath);
        }

        var extractRoot = Path.Combine(Path.GetTempPath(), "MinePortal", "import", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(extractRoot);

        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ZipFile.ExtractToDirectory(archivePath, extractRoot);
            }, cancellationToken);

            var documentPath = Path.Combine(extractRoot, "instance.json");
            if (!File.Exists(documentPath))
            {
                return await ImportPlainGameDirectoryArchiveAsync(
                    archivePath,
                    extractRoot,
                    cancellationToken);
            }

            await using var stream = File.OpenRead(documentPath);
            var document = await JsonSerializer.DeserializeAsync<InstanceExportDocument>(stream, SerializerOptions, cancellationToken)
                           ?? throw new InvalidDataException("The archive instance.json could not be read.");

            document.MigrateToCurrent();

            if (document.Instance is null
                || string.IsNullOrWhiteSpace(document.Instance.Name)
                || string.IsNullOrWhiteSpace(document.Instance.MinecraftVersion))
            {
                throw new InvalidDataException("The archive instance metadata is incomplete.");
            }

            var sourceGameDirectory = Path.Combine(extractRoot, "minecraft");
            if (!Directory.Exists(sourceGameDirectory))
            {
                throw new InvalidDataException("The archive is missing the minecraft/ game directory.");
            }

            var importedId = Guid.NewGuid().ToString("N");
            var destinationGameDirectory = Path.Combine(appDataPaths.InstancesDirectory, importedId);
            Directory.CreateDirectory(appDataPaths.InstancesDirectory);

            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                CopyDirectory(sourceGameDirectory, destinationGameDirectory, cancellationToken);
            }, cancellationToken);

            var importedName = await EnsureUniqueInstanceNameAsync(document.Instance.Name, cancellationToken);
            var imported = document.Instance with
            {
                Id = importedId,
                Name = importedName,
                LastPlayed = null,
                TotalPlayTimeSeconds = 0,
                HasUpdate = false,
                IsInstalled = true,
                IconPath = null,
                GameDirectory = destinationGameDirectory,
                JavaExecutablePath = string.Empty
            };

            return await FinalizeImportedInstanceAsync(imported, cancellationToken);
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
                // Best-effort cleanup of temporary extract directory.
            }
        }
    }

    private async Task<MinecraftInstance> ImportPlainGameDirectoryArchiveAsync(
        string archivePath,
        string extractRoot,
        CancellationToken cancellationToken)
    {
        var sourceGameDirectory = ResolveImportedGameDirectory(extractRoot);
        var importedId = Guid.NewGuid().ToString("N");
        var destinationGameDirectory = Path.Combine(appDataPaths.InstancesDirectory, importedId);
        Directory.CreateDirectory(appDataPaths.InstancesDirectory);

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            CopyDirectory(sourceGameDirectory, destinationGameDirectory, cancellationToken);
        }, cancellationToken);

        var instanceName = Path.GetFileNameWithoutExtension(archivePath);
        if (instanceName.EndsWith(".mineportal", StringComparison.OrdinalIgnoreCase))
        {
            instanceName = Path.GetFileNameWithoutExtension(instanceName);
        }

        if (string.IsNullOrWhiteSpace(instanceName))
        {
            instanceName = "Imported Game";
        }

        instanceName = await EnsureUniqueInstanceNameAsync(instanceName, cancellationToken);

        var imported = new MinecraftInstance(
            importedId,
            instanceName,
            InstanceType.Vanilla,
            "unknown",
            null,
            null,
            null,
            0,
            true,
            false)
        {
            GameDirectory = destinationGameDirectory,
            JavaExecutablePath = string.Empty
        };

        return await FinalizeImportedInstanceAsync(imported, cancellationToken);
    }

    private static string ResolveImportedGameDirectory(string extractRoot)
    {
        var nestedMinecraft = Path.Combine(extractRoot, "minecraft");
        if (Directory.Exists(nestedMinecraft))
        {
            return nestedMinecraft;
        }

        var nestedDotMinecraft = Path.Combine(extractRoot, ".minecraft");
        if (Directory.Exists(nestedDotMinecraft))
        {
            return nestedDotMinecraft;
        }

        if (Directory.Exists(Path.Combine(extractRoot, "mods"))
            || Directory.Exists(Path.Combine(extractRoot, "saves"))
            || File.Exists(Path.Combine(extractRoot, "options.txt")))
        {
            return extractRoot;
        }

        var singleChild = Directory.GetDirectories(extractRoot);
        if (singleChild.Length == 1)
        {
            var child = singleChild[0];
            if (Directory.Exists(Path.Combine(child, "mods"))
                || Directory.Exists(Path.Combine(child, "saves"))
                || File.Exists(Path.Combine(child, "options.txt"))
                || string.Equals(Path.GetFileName(child), "minecraft", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetFileName(child), ".minecraft", StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        throw new InvalidDataException(
            "The archive is not a MinePortal instance (missing instance.json) and does not look like a Minecraft game folder.");
    }

    public Task<MinecraftInstance> ImportFromPrismFolderAsync(
        string folderPath,
        CancellationToken cancellationToken = default) =>
        ImportPrismInstanceCoreAsync(
            folderPath,
            managedMinecraftDirectory: null,
            prismRoot: null,
            syncManagedLayout: true,
            cancellationToken);

    private async Task<MinecraftInstance> ImportPrismInstanceCoreAsync(
        string folderPath,
        string? managedMinecraftDirectory,
        string? prismRoot,
        bool syncManagedLayout,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            throw new DirectoryNotFoundException("The Prism/MultiMC instance folder was not found.");
        }

        var mmcPackPath = Path.Combine(folderPath, "mmc-pack.json");
        var instanceCfgPath = Path.Combine(folderPath, "instance.cfg");
        if (!File.Exists(mmcPackPath))
        {
            throw new InvalidDataException("The folder is missing mmc-pack.json.");
        }

        if (!File.Exists(instanceCfgPath))
        {
            throw new InvalidDataException("The folder is missing instance.cfg.");
        }

        await using var mmcStream = File.OpenRead(mmcPackPath);
        var mmcPack = await JsonSerializer.DeserializeAsync<MmcPackDocument>(mmcStream, SerializerOptions, cancellationToken)
                      ?? throw new InvalidDataException("mmc-pack.json could not be read.");

        var minecraftVersion = ResolveMinecraftVersion(mmcPack);
        var (instanceType, modLoaderVersion) = ResolveModLoader(mmcPack);
        var instanceSettings = ParseInstanceCfg(instanceCfgPath);

        var instanceName = ResolveInstanceName(instanceSettings, folderPath);
        instanceName = await EnsureUniqueInstanceNameAsync(instanceName, cancellationToken);
        var minimumRamMb = TryReadMemoryMb(instanceSettings, "MinMem", "MinMemAlloc");
        var maximumRamMb = TryReadMemoryMb(instanceSettings, "MaxMem", "MaxMemAlloc");
        var jvmArguments = instanceSettings.TryGetValue("JvmArgs", out var jvmArgs) ? jvmArgs : string.Empty;
        var javaExecutablePath = ResolveJavaPathFromCfg(instanceSettings);
        if (TryReadMinePortalInstanceType(instanceSettings, out var minePortalType))
        {
            instanceType = minePortalType;
        }

        var sourceGameDirectory = ResolvePrismGameDirectory(folderPath);
        var importedId = Guid.NewGuid().ToString("N");
        var destinationGameDirectory = Path.Combine(appDataPaths.InstancesDirectory, importedId);
        Directory.CreateDirectory(appDataPaths.InstancesDirectory);
        managedMinecraftDirectory ??= await ResolveManagedMinecraftDirectoryAsync(cancellationToken);
        prismRoot ??= ResolvePrismLauncherRoot(folderPath);

        string? importedIconPath = null;
        try
        {
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                CopyDirectory(sourceGameDirectory, destinationGameDirectory, cancellationToken);
                if (prismRoot is not null)
                {
                    ImportSharedPrismAssets(
                        prismRoot,
                        managedMinecraftDirectory,
                        destinationGameDirectory,
                        syncManagedLayout,
                        cancellationToken);
                }

                importedIconPath = TryImportPrismIcon(folderPath, importedId, cancellationToken);
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TryDeleteDirectory(destinationGameDirectory);
            throw new InvalidDataException(
                $"Prism import failed while copying game or shared assets: {exception.Message}",
                exception);
        }

        var imported = new MinecraftInstance(
            importedId,
            instanceName,
            instanceType,
            minecraftVersion,
            modLoaderVersion,
            importedIconPath,
            null,
            0,
            true,
            false)
        {
            GameDirectory = destinationGameDirectory,
            JavaExecutablePath = javaExecutablePath,
            JvmArguments = jvmArguments
        };

        if (minimumRamMb is not null)
        {
            imported = imported with { MinimumRamMb = minimumRamMb.Value };
        }

        if (maximumRamMb is not null)
        {
            imported = imported with { MaximumRamMb = maximumRamMb.Value };
        }

        imported = ApplyImportedMetadata(imported, instanceSettings);

        return await FinalizeImportedInstanceAsync(imported, cancellationToken);
    }

    public async Task<IReadOnlyList<MinecraftInstance>> ImportFromPrismInstancesRootAsync(
        string folderPath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            throw new DirectoryNotFoundException("The Prism/MultiMC folder was not found.");
        }

        var instancesRoot = ResolvePrismInstancesRoot(folderPath);
        var instanceFolders = Directory.EnumerateDirectories(instancesRoot)
            .Where(IsPrismInstanceFolder)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (instanceFolders.Count == 0)
        {
            throw new InvalidDataException(
                "No Prism/MultiMC instances with mmc-pack.json and instance.cfg were found.");
        }

        var managedMinecraftDirectory = await ResolveManagedMinecraftDirectoryAsync(cancellationToken);
        var prismRoot = ResolvePrismLauncherRoot(instancesRoot) ?? ResolvePrismLauncherRoot(folderPath);
        if (prismRoot is not null)
        {
            await Task.Run(
                () => ImportSharedPrismAssets(
                    prismRoot,
                    managedMinecraftDirectory,
                    instanceGameDirectory: null,
                    syncManagedLayout: true,
                    cancellationToken),
                cancellationToken);
        }

        var imported = new List<MinecraftInstance>(instanceFolders.Count);
        foreach (var instanceFolder in instanceFolders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            imported.Add(await ImportPrismInstanceCoreAsync(
                instanceFolder,
                managedMinecraftDirectory,
                prismRoot,
                syncManagedLayout: false,
                cancellationToken));
        }

        return imported;
    }

    public async Task ExportToPrismFolderAsync(
        MinecraftInstance instance,
        string destinationFolder,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationFolder))
        {
            throw new ArgumentException("Destination folder is required.", nameof(destinationFolder));
        }

        if (string.IsNullOrWhiteSpace(instance.GameDirectory) || !Directory.Exists(instance.GameDirectory))
        {
            throw new DirectoryNotFoundException($"The game directory for '{instance.Name}' was not found.");
        }

        Directory.CreateDirectory(destinationFolder);

        var mmcPack = BuildMmcPackDocument(instance);
        var mmcPackPath = Path.Combine(destinationFolder, "mmc-pack.json");
        await using (var mmcStream = new FileStream(mmcPackPath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
        {
            await JsonSerializer.SerializeAsync(mmcStream, mmcPack, SerializerOptions, cancellationToken);
        }

        var instanceCfgPath = Path.Combine(destinationFolder, "instance.cfg");
        await File.WriteAllTextAsync(instanceCfgPath, BuildInstanceCfg(instance), cancellationToken);

        var managedMinecraftDirectory = await ResolveManagedMinecraftDirectoryAsync(cancellationToken);
        var destinationGameDirectory = Path.Combine(destinationFolder, "minecraft");
        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(destinationGameDirectory))
            {
                Directory.Delete(destinationGameDirectory, recursive: true);
            }

            CopyDirectory(instance.GameDirectory, destinationGameDirectory, cancellationToken);

            // Instance-local copies Prism expects when shared roots are absent.
            ExportSharedIntoInstanceGameDirectory(
                managedMinecraftDirectory,
                destinationGameDirectory,
                cancellationToken);

            var prismRoot = ResolvePrismLauncherRoot(destinationFolder)
                            ?? ResolveExportPrismRoot(destinationFolder);
            ExportSharedPrismAssets(managedMinecraftDirectory, prismRoot, cancellationToken);
            TryExportInstanceIcon(instance, destinationFolder, cancellationToken);
        }, cancellationToken);
    }

    private static MmcPackDocument BuildMmcPackDocument(MinecraftInstance instance)
    {
        var components = new List<MmcPackComponent>
        {
            new()
            {
                Uid = "net.minecraft",
                Version = instance.MinecraftVersion
            }
        };

        if (TryResolveModLoaderComponent(instance, out var loaderUid, out var loaderVersion)
            && !string.IsNullOrWhiteSpace(loaderUid)
            && !string.IsNullOrWhiteSpace(loaderVersion))
        {
            components.Add(new MmcPackComponent
            {
                Uid = loaderUid,
                Version = loaderVersion
            });
        }

        return new MmcPackDocument { Components = components };
    }

    private static bool TryResolveModLoaderComponent(
        MinecraftInstance instance,
        out string loaderUid,
        out string loaderVersion)
    {
        loaderUid = string.Empty;
        loaderVersion = string.Empty;

        if (ModLoaderUidByInstanceType.TryGetValue(instance.Type, out var mappedUid)
            && !string.IsNullOrWhiteSpace(instance.ModLoaderVersion))
        {
            loaderUid = mappedUid;
            loaderVersion = instance.ModLoaderVersion.Trim();
            return true;
        }

        if (instance.Type is not (InstanceType.CurseForge or InstanceType.Modrinth)
            || string.IsNullOrWhiteSpace(instance.ModLoaderVersion))
        {
            return false;
        }

        var normalized = instance.ModLoaderVersion.Trim();
        var lower = normalized.ToLowerInvariant();
        if (lower.Contains("fabric", StringComparison.Ordinal))
        {
            loaderUid = "net.fabricmc.fabric-loader";
            loaderVersion = ExtractPrefixedLoaderVersion(normalized, "fabric-loader-") ?? normalized;
            return true;
        }

        if (lower.Contains("quilt", StringComparison.Ordinal))
        {
            loaderUid = "org.quiltmc.quilt-loader";
            loaderVersion = ExtractPrefixedLoaderVersion(normalized, "quilt-loader-") ?? normalized;
            return true;
        }

        if (lower.Contains("neoforge", StringComparison.Ordinal))
        {
            loaderUid = "net.neoforged";
            loaderVersion = ExtractPrefixedLoaderVersion(normalized, "neoforge-") ?? normalized;
            return true;
        }

        if (lower.Contains("forge", StringComparison.Ordinal))
        {
            loaderUid = "net.minecraftforge";
            loaderVersion = ExtractPrefixedLoaderVersion(normalized, "forge-") ?? normalized;
            return true;
        }

        return false;
    }

    private static string? ExtractPrefixedLoaderVersion(string value, string prefix)
    {
        if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return value[prefix.Length..];
        }

        return null;
    }

    private static string BuildInstanceCfg(MinecraftInstance instance)
    {
        var lines = new List<string>
        {
            "[General]",
            $"name={instance.Name}",
            $"MinMemAlloc={instance.MinimumRamMb}",
            $"MaxMemAlloc={instance.MaximumRamMb}",
            $"MinePortalInstanceType={instance.Type}"
        };

        if (!string.IsNullOrWhiteSpace(instance.JvmArguments))
        {
            lines.Add($"JvmArgs={instance.JvmArguments}");
        }

        if (!string.IsNullOrWhiteSpace(instance.JavaExecutablePath))
        {
            lines.Add($"JavaPath={instance.JavaExecutablePath.Trim()}");
            lines.Add($"OverrideJavaLocation=true");
        }

        if (instance.CurseForgeProjectId > 0)
        {
            lines.Add($"MinePortalCurseForgeProjectId={instance.CurseForgeProjectId}");
        }

        if (instance.CurseForgeFileId > 0)
        {
            lines.Add($"MinePortalCurseForgeFileId={instance.CurseForgeFileId}");
        }

        if (!string.IsNullOrWhiteSpace(instance.CurseForgeSlug))
        {
            lines.Add($"MinePortalCurseForgeSlug={instance.CurseForgeSlug.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(instance.ModrinthProjectId))
        {
            lines.Add($"MinePortalModrinthProjectId={instance.ModrinthProjectId.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(instance.ModrinthVersionId))
        {
            lines.Add($"MinePortalModrinthVersionId={instance.ModrinthVersionId.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(instance.ModrinthSlug))
        {
            lines.Add($"MinePortalModrinthSlug={instance.ModrinthSlug.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(instance.IconUrl))
        {
            lines.Add($"MinePortalIconUrl={instance.IconUrl.Trim()}");
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static MinecraftInstance ApplyImportedMetadata(
        MinecraftInstance instance,
        IReadOnlyDictionary<string, string> instanceSettings) =>
        ApplyPrismManagedPackMetadata(
            ApplyMinePortalMetadata(instance, instanceSettings),
            instanceSettings);

    private static MinecraftInstance ApplyMinePortalMetadata(
        MinecraftInstance instance,
        IReadOnlyDictionary<string, string> instanceSettings)
    {
        var curseForgeProjectId = TryReadPositiveInt(instanceSettings, "MinePortalCurseForgeProjectId")
                                  ?? instance.CurseForgeProjectId;
        var curseForgeFileId = TryReadPositiveInt(instanceSettings, "MinePortalCurseForgeFileId")
                               ?? instance.CurseForgeFileId;
        var curseForgeSlug = TryReadString(instanceSettings, "MinePortalCurseForgeSlug")
                             ?? instance.CurseForgeSlug;
        var modrinthProjectId = TryReadString(instanceSettings, "MinePortalModrinthProjectId")
                                ?? instance.ModrinthProjectId;
        var modrinthVersionId = TryReadString(instanceSettings, "MinePortalModrinthVersionId")
                                ?? instance.ModrinthVersionId;
        var modrinthSlug = TryReadString(instanceSettings, "MinePortalModrinthSlug")
                           ?? instance.ModrinthSlug;
        var iconUrl = TryReadString(instanceSettings, "MinePortalIconUrl") ?? instance.IconUrl;

        return instance with
        {
            CurseForgeProjectId = curseForgeProjectId,
            CurseForgeFileId = curseForgeFileId,
            CurseForgeSlug = curseForgeSlug,
            ModrinthProjectId = modrinthProjectId,
            ModrinthVersionId = modrinthVersionId,
            ModrinthSlug = modrinthSlug,
            IconUrl = iconUrl
        };
    }

    private static MinecraftInstance ApplyPrismManagedPackMetadata(
        MinecraftInstance instance,
        IReadOnlyDictionary<string, string> instanceSettings)
    {
        var managedPackType = NormalizeManagedPackType(TryReadString(instanceSettings, "ManagedPackType"));
        var instanceType = instance.Type;
        if (managedPackType == ManagedPackTypeFlame)
        {
            instanceType = InstanceType.CurseForge;
        }
        else if (managedPackType == ManagedPackTypeModrinth)
        {
            instanceType = InstanceType.Modrinth;
        }

        var curseForgeProjectId = instance.CurseForgeProjectId;
        if (curseForgeProjectId <= 0)
        {
            curseForgeProjectId = TryReadPositiveInt(instanceSettings, "CurseForgeProjectId")
                                  ?? TryReadPositiveInt(instanceSettings, "CurseForgeProjectID")
                                  ?? 0;
            if (curseForgeProjectId <= 0 && managedPackType == ManagedPackTypeFlame)
            {
                curseForgeProjectId = TryReadPositiveInt(instanceSettings, "ManagedPackID") ?? 0;
            }
        }

        var curseForgeFileId = instance.CurseForgeFileId;
        if (curseForgeFileId <= 0)
        {
            curseForgeFileId = TryReadPositiveInt(instanceSettings, "CurseForgeFileId")
                               ?? TryReadPositiveInt(instanceSettings, "CurseForgeFileID")
                               ?? 0;
            if (curseForgeFileId <= 0 && managedPackType == ManagedPackTypeFlame)
            {
                curseForgeFileId = TryReadPositiveInt(instanceSettings, "ManagedPackVersionID") ?? 0;
            }
        }

        var modrinthProjectId = instance.ModrinthProjectId;
        if (string.IsNullOrWhiteSpace(modrinthProjectId))
        {
            modrinthProjectId = TryReadString(instanceSettings, "ModrinthProjectId")
                                ?? TryReadString(instanceSettings, "ModrinthProject")
                                ?? string.Empty;
            if (string.IsNullOrWhiteSpace(modrinthProjectId) && managedPackType == ManagedPackTypeModrinth)
            {
                modrinthProjectId = TryReadString(instanceSettings, "ManagedPackID") ?? string.Empty;
            }
        }

        var modrinthVersionId = instance.ModrinthVersionId;
        if (string.IsNullOrWhiteSpace(modrinthVersionId))
        {
            modrinthVersionId = TryReadString(instanceSettings, "ModrinthVersionId")
                                ?? TryReadString(instanceSettings, "ModrinthVersion")
                                ?? string.Empty;
            if (string.IsNullOrWhiteSpace(modrinthVersionId) && managedPackType == ManagedPackTypeModrinth)
            {
                modrinthVersionId = TryReadString(instanceSettings, "ManagedPackVersionID") ?? string.Empty;
            }
        }

        var curseForgeSlug = instance.CurseForgeSlug;
        if (string.IsNullOrWhiteSpace(curseForgeSlug)
            && managedPackType == ManagedPackTypeFlame)
        {
            curseForgeSlug = TryReadString(instanceSettings, "ManagedPackName") ?? curseForgeSlug;
        }

        var modrinthSlug = instance.ModrinthSlug;
        if (string.IsNullOrWhiteSpace(modrinthSlug)
            && managedPackType == ManagedPackTypeModrinth)
        {
            modrinthSlug = TryReadString(instanceSettings, "ManagedPackName") ?? modrinthSlug;
        }

        return instance with
        {
            Type = instanceType,
            CurseForgeProjectId = curseForgeProjectId,
            CurseForgeFileId = curseForgeFileId,
            CurseForgeSlug = curseForgeSlug,
            ModrinthProjectId = modrinthProjectId,
            ModrinthVersionId = modrinthVersionId,
            ModrinthSlug = modrinthSlug
        };
    }

    private const string ManagedPackTypeFlame = "flame";
    private const string ManagedPackTypeModrinth = "modrinth";

    private static string? NormalizeManagedPackType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var normalized = raw.Trim().ToLowerInvariant();
        return normalized switch
        {
            ManagedPackTypeFlame or "curseforge" => ManagedPackTypeFlame,
            ManagedPackTypeModrinth => ManagedPackTypeModrinth,
            _ => normalized
        };
    }

    private async Task<MinecraftInstance> FinalizeImportedInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken)
    {
        var finalized = instance;
        if (string.IsNullOrWhiteSpace(finalized.IconPath)
            && !string.IsNullOrWhiteSpace(finalized.IconUrl))
        {
            var cachedIconPath = await iconCacheService.EnsureCachedAsync(
                finalized.Id,
                finalized.IconUrl,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(cachedIconPath))
            {
                finalized = finalized with { IconPath = cachedIconPath };
            }
        }

        return await instanceService.RegisterImportedInstanceAsync(finalized, cancellationToken);
    }

    private static bool TryReadMinePortalInstanceType(
        IReadOnlyDictionary<string, string> instanceSettings,
        out InstanceType instanceType)
    {
        instanceType = InstanceType.Vanilla;
        if (!instanceSettings.TryGetValue("MinePortalInstanceType", out var raw)
            || string.IsNullOrWhiteSpace(raw)
            || !Enum.TryParse(raw.Trim(), ignoreCase: true, out instanceType))
        {
            return false;
        }

        return true;
    }

    private static int? TryReadPositiveInt(IReadOnlyDictionary<string, string> instanceSettings, string key)
    {
        if (!instanceSettings.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
    }

    private static string? TryReadString(IReadOnlyDictionary<string, string> instanceSettings, string key)
    {
        if (!instanceSettings.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return raw.Trim();
    }

    private static string ResolveMinecraftVersion(MmcPackDocument mmcPack)
    {
        var minecraftComponent = mmcPack.Components.FirstOrDefault(component =>
            string.Equals(component.Uid, "net.minecraft", StringComparison.Ordinal) && !component.Disabled);

        if (minecraftComponent is null || string.IsNullOrWhiteSpace(minecraftComponent.Version))
        {
            throw new InvalidDataException("mmc-pack.json is missing a net.minecraft component version.");
        }

        return minecraftComponent.Version;
    }

    private static (InstanceType Type, string? ModLoaderVersion) ResolveModLoader(MmcPackDocument mmcPack)
    {
        foreach (var component in mmcPack.Components)
        {
            if (component.Disabled || string.IsNullOrWhiteSpace(component.Uid))
            {
                continue;
            }

            if (!KnownModLoaderUids.TryGetValue(component.Uid, out var instanceType))
            {
                continue;
            }

            return (instanceType, string.IsNullOrWhiteSpace(component.Version) ? null : component.Version);
        }

        return (InstanceType.Vanilla, null);
    }

    private static string ResolveInstanceName(IReadOnlyDictionary<string, string> instanceSettings, string folderPath)
    {
        if (instanceSettings.TryGetValue("name", out var configuredName)
            && !string.IsNullOrWhiteSpace(configuredName))
        {
            return configuredName;
        }

        return new DirectoryInfo(folderPath).Name;
    }

    private static int? TryReadMemoryMb(IReadOnlyDictionary<string, string> instanceSettings, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!instanceSettings.TryGetValue(key, out var rawValue) || string.IsNullOrWhiteSpace(rawValue))
            {
                continue;
            }

            if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var megabytes) && megabytes > 0)
            {
                return megabytes;
            }
        }

        return null;
    }

    private static Dictionary<string, string> ParseInstanceCfg(string instanceCfgPath)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadAllLines(instanceCfgPath))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('['))
            {
                continue;
            }

            var separatorIndex = trimmed.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = trimmed[..separatorIndex].Trim();
            var value = trimmed[(separatorIndex + 1)..].Trim();
            settings[key] = value;
        }

        return settings;
    }

    private static string ResolvePrismGameDirectory(string folderPath)
    {
        var minecraftDirectory = Path.Combine(folderPath, "minecraft");
        if (Directory.Exists(minecraftDirectory))
        {
            return minecraftDirectory;
        }

        var dotMinecraftDirectory = Path.Combine(folderPath, ".minecraft");
        if (Directory.Exists(dotMinecraftDirectory))
        {
            return dotMinecraftDirectory;
        }

        throw new InvalidDataException("The folder is missing a minecraft/ or .minecraft/ game directory.");
    }

    private async Task<string> ResolveManagedMinecraftDirectoryAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsService.LoadAsync(cancellationToken);
        var managed = string.IsNullOrWhiteSpace(settings.MinecraftDirectory)
            ? appDataPaths.MinecraftDirectory
            : settings.MinecraftDirectory.Trim();
        Directory.CreateDirectory(managed);
        return managed;
    }

    private static string ResolvePrismInstancesRoot(string folderPath)
    {
        var nestedInstances = Path.Combine(folderPath, "instances");
        if (Directory.Exists(nestedInstances)
            && Directory.EnumerateDirectories(nestedInstances).Any(IsPrismInstanceFolder))
        {
            return nestedInstances;
        }

        if (Directory.EnumerateDirectories(folderPath).Any(IsPrismInstanceFolder))
        {
            return folderPath;
        }

        throw new InvalidDataException(
            "Select a Prism/MultiMC instances folder (or the launcher root that contains instances/).");
    }

    private static bool IsPrismInstanceFolder(string folderPath) =>
        File.Exists(Path.Combine(folderPath, "mmc-pack.json"))
        && File.Exists(Path.Combine(folderPath, "instance.cfg"));

    private static string? ResolvePrismLauncherRoot(string startPath)
    {
        var current = new DirectoryInfo(Path.GetFullPath(startPath));
        for (var depth = 0; current is not null && depth < 6; depth++, current = current.Parent)
        {
            var metaDirectory = Path.Combine(current.FullName, "meta");
            var librariesDirectory = Path.Combine(current.FullName, "libraries");
            var versionsDirectory = Path.Combine(current.FullName, "versions");
            var hasMeta = Directory.Exists(metaDirectory);
            var hasLibraries = Directory.Exists(librariesDirectory);
            var hasVersions = Directory.Exists(versionsDirectory);
            if (hasMeta || hasLibraries || hasVersions)
            {
                return current.FullName;
            }

            if (string.Equals(current.Name, "instances", StringComparison.OrdinalIgnoreCase)
                && current.Parent is not null)
            {
                var parent = current.Parent.FullName;
                if (Directory.Exists(Path.Combine(parent, "meta"))
                    || Directory.Exists(Path.Combine(parent, "libraries"))
                    || Directory.Exists(Path.Combine(parent, "versions")))
                {
                    return parent;
                }
            }
        }

        return null;
    }

    private static string ResolveExportPrismRoot(string destinationFolder)
    {
        var destination = new DirectoryInfo(Path.GetFullPath(destinationFolder));
        if (destination.Parent is not null
            && string.Equals(destination.Parent.Name, "instances", StringComparison.OrdinalIgnoreCase)
            && destination.Parent.Parent is not null)
        {
            return destination.Parent.Parent.FullName;
        }

        return destination.Parent?.FullName ?? destination.FullName;
    }

    private static void ExportSharedPrismAssets(
        string managedMinecraftDirectory,
        string prismRoot,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(prismRoot);
        foreach (var relativeFolder in new[] { "libraries", "versions", "meta" })
        {
            var source = Path.Combine(managedMinecraftDirectory, relativeFolder);
            if (!Directory.Exists(source))
            {
                continue;
            }

            MergeCopyDirectory(source, Path.Combine(prismRoot, relativeFolder), cancellationToken);
        }
    }

    private static void ExportSharedIntoInstanceGameDirectory(
        string managedMinecraftDirectory,
        string instanceGameDirectory,
        CancellationToken cancellationToken)
    {
        foreach (var relativeFolder in new[] { "libraries", "versions" })
        {
            var source = Path.Combine(managedMinecraftDirectory, relativeFolder);
            if (!Directory.Exists(source))
            {
                continue;
            }

            MergeCopyDirectory(source, Path.Combine(instanceGameDirectory, relativeFolder), cancellationToken);
        }
    }

    private static void TryExportInstanceIcon(
        MinecraftInstance instance,
        string destinationFolder,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(instance.IconPath) || !File.Exists(instance.IconPath))
        {
            return;
        }

        var extension = Path.GetExtension(instance.IconPath);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".png";
        }

        var destinationIcon = Path.Combine(
            destinationFolder,
            string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                ? "icon.png"
                : $"icon{extension.ToLowerInvariant()}");
        File.Copy(instance.IconPath, destinationIcon, overwrite: true);
    }

    private string? TryImportPrismIcon(
        string folderPath,
        string instanceId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? sourceIcon = null;
        foreach (var candidate in new[] { "icon.png", "icon.jpg", "icon.jpeg", "icon.webp" })
        {
            var path = Path.Combine(folderPath, candidate);
            if (File.Exists(path))
            {
                sourceIcon = path;
                break;
            }
        }

        if (sourceIcon is null)
        {
            return null;
        }

        Directory.CreateDirectory(appDataPaths.IconsDirectory);
        var extension = Path.GetExtension(sourceIcon);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = ".png";
        }

        var destination = Path.Combine(appDataPaths.IconsDirectory, $"{instanceId}{extension.ToLowerInvariant()}");
        File.Copy(sourceIcon, destination, overwrite: true);
        return destination;
    }

    private async Task<string> EnsureUniqueInstanceNameAsync(string desiredName, CancellationToken cancellationToken)
    {
        var baseName = string.IsNullOrWhiteSpace(desiredName) ? "Imported instance" : desiredName.Trim();
        var existing = await instanceService.GetInstancesAsync(cancellationToken);
        var taken = existing
            .Select(instance => instance.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!taken.Contains(baseName))
        {
            return baseName;
        }

        for (var suffix = 2; suffix < 10_000; suffix++)
        {
            var candidate = $"{baseName} ({suffix})";
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }

        return $"{baseName} ({Guid.NewGuid():N})";
    }

    private static string ResolveJavaPathFromCfg(IReadOnlyDictionary<string, string> instanceSettings)
    {
        foreach (var key in new[] { "JavaPath", "JavaPathOverride", "JavaExecutable", "Java" })
        {
            if (instanceSettings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        if (instanceSettings.TryGetValue("OverrideJavaLocation", out var overrideFlag)
            && bool.TryParse(overrideFlag, out var enabled)
            && enabled
            && instanceSettings.TryGetValue("JavaPath", out var overridePath)
            && !string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath.Trim();
        }

        return string.Empty;
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup after a failed import copy.
        }
    }

    private static void ImportSharedPrismAssets(
        string prismRoot,
        string managedMinecraftDirectory,
        string? instanceGameDirectory,
        bool syncManagedLayout,
        CancellationToken cancellationToken)
    {
        var failures = new List<string>();
        foreach (var relativeFolder in new[] { "libraries", "versions", "meta" })
        {
            var source = Path.Combine(prismRoot, relativeFolder);
            if (!Directory.Exists(source))
            {
                continue;
            }

            try
            {
                if (syncManagedLayout)
                {
                    MergeCopyDirectory(source, Path.Combine(managedMinecraftDirectory, relativeFolder), cancellationToken);
                }

                if (!string.IsNullOrWhiteSpace(instanceGameDirectory)
                    && relativeFolder is "libraries" or "versions")
                {
                    MergeCopyDirectory(source, Path.Combine(instanceGameDirectory, relativeFolder), cancellationToken);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures.Add($"{relativeFolder}: {exception.Message}");
            }
        }

        if (failures.Count > 0)
        {
            throw new IOException(
                "Partial Prism shared-asset copy failed: " + string.Join("; ", failures));
        }
    }

    private static void MergeCopyDirectory(
        string sourceDirectory,
        string destinationDirectory,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relative));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, file);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private sealed class MmcPackDocument
    {
        public int FormatVersion { get; init; } = 1;

        public List<MmcPackComponent> Components { get; init; } = [];
    }

    private sealed class MmcPackComponent
    {
        public string Uid { get; init; } = string.Empty;

        public string? Version { get; init; }

        public bool Disabled { get; init; }
    }

    private static void AddGameDirectoryEntries(
        ZipArchive archive,
        string gameDirectory,
        CancellationToken cancellationToken)
    {
        foreach (var filePath in Directory.EnumerateFiles(gameDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relativePath = Path.GetRelativePath(gameDirectory, filePath);
            var archivePath = Path.Combine("minecraft", relativePath).Replace('\\', '/');
            archive.CreateEntryFromFile(filePath, archivePath, CompressionLevel.Optimal);
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relative));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceDirectory, file);
            var destination = Path.Combine(destinationDirectory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }
}
