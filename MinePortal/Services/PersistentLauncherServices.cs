using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class InstanceService(
    IJsonFileStore jsonFileStore,
    IAppDataPaths appDataPaths) : IInstanceService
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<IReadOnlyList<MinecraftInstance>> GetInstancesAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            return store.Instances
                .OrderByDescending(instance => instance.LastPlayed)
                .ThenBy(instance => instance.Name)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> CreateVanillaInstanceAsync(string name, string version, CancellationToken cancellationToken = default)
    {
        return await CreateVanillaInstanceAsync(
            new MinecraftInstanceConfiguration
            {
                Name = name,
                MinecraftVersion = version
            },
            cancellationToken);
    }

    public async Task<MinecraftInstance> CreateVanillaInstanceAsync(MinecraftInstanceConfiguration configuration, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var instanceId = Guid.NewGuid().ToString("N");
            var normalizedConfiguration = NormalizeConfiguration(configuration, instanceId);
            var instance = new MinecraftInstance(
                instanceId,
                normalizedConfiguration.Name,
                InstanceType.Vanilla,
                normalizedConfiguration.MinecraftVersion,
                null,
                null,
                null,
                0,
                false,
                false)
            {
                GameDirectory = normalizedConfiguration.GameDirectory,
                MinimumRamMb = normalizedConfiguration.MinimumRamMb,
                MaximumRamMb = normalizedConfiguration.MaximumRamMb,
                JavaExecutablePath = normalizedConfiguration.JavaExecutablePath,
                JvmArguments = normalizedConfiguration.JvmArguments,
                ScreenWidth = normalizedConfiguration.ScreenWidth,
                ScreenHeight = normalizedConfiguration.ScreenHeight
            };

            store.Instances.Insert(0, instance);
            await SaveStoreAsync(store, cancellationToken);
            return instance;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> CreateModLoaderInstanceAsync(
        MinecraftInstanceConfiguration configuration,
        InstanceType loaderType,
        string modLoaderVersion,
        CancellationToken cancellationToken = default)
    {
        if (loaderType is not (InstanceType.Forge or InstanceType.NeoForge or InstanceType.Fabric or InstanceType.Quilt))
        {
            throw new ArgumentOutOfRangeException(
                nameof(loaderType),
                loaderType,
                "Loader type must be Forge, NeoForge, Fabric, or Quilt.");
        }

        if (string.IsNullOrWhiteSpace(modLoaderVersion))
        {
            throw new ArgumentException("Mod loader version is required.", nameof(modLoaderVersion));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var instanceId = Guid.NewGuid().ToString("N");
            var normalizedConfiguration = NormalizeConfiguration(configuration, instanceId);
            var instance = new MinecraftInstance(
                instanceId,
                normalizedConfiguration.Name,
                loaderType,
                normalizedConfiguration.MinecraftVersion,
                modLoaderVersion.Trim(),
                null,
                null,
                0,
                false,
                false)
            {
                GameDirectory = normalizedConfiguration.GameDirectory,
                MinimumRamMb = normalizedConfiguration.MinimumRamMb,
                MaximumRamMb = normalizedConfiguration.MaximumRamMb,
                JavaExecutablePath = normalizedConfiguration.JavaExecutablePath,
                JvmArguments = normalizedConfiguration.JvmArguments,
                ScreenWidth = normalizedConfiguration.ScreenWidth,
                ScreenHeight = normalizedConfiguration.ScreenHeight
            };

            store.Instances.Insert(0, instance);
            await SaveStoreAsync(store, cancellationToken);
            return instance;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> CreateCurseForgeInstanceAsync(
        MinecraftInstanceConfiguration configuration,
        string? modLoaderVersion,
        int curseForgeProjectId,
        int curseForgeFileId,
        string curseForgeSlug,
        string curseForgeManifestName,
        int curseForgeRequiredFileCount,
        string? iconUrl = null,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var instanceId = Guid.NewGuid().ToString("N");
            var normalizedConfiguration = NormalizeConfiguration(configuration, instanceId);
            var instance = new MinecraftInstance(
                instanceId,
                normalizedConfiguration.Name,
                InstanceType.CurseForge,
                normalizedConfiguration.MinecraftVersion,
                string.IsNullOrWhiteSpace(modLoaderVersion) ? null : modLoaderVersion.Trim(),
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = normalizedConfiguration.GameDirectory,
                MinimumRamMb = normalizedConfiguration.MinimumRamMb,
                MaximumRamMb = normalizedConfiguration.MaximumRamMb,
                JavaExecutablePath = normalizedConfiguration.JavaExecutablePath,
                JvmArguments = normalizedConfiguration.JvmArguments,
                ScreenWidth = normalizedConfiguration.ScreenWidth,
                ScreenHeight = normalizedConfiguration.ScreenHeight,
                CurseForgeProjectId = Math.Max(0, curseForgeProjectId),
                CurseForgeFileId = Math.Max(0, curseForgeFileId),
                CurseForgeSlug = curseForgeSlug.Trim(),
                CurseForgeManifestName = curseForgeManifestName.Trim(),
                CurseForgeRequiredFileCount = Math.Max(0, curseForgeRequiredFileCount),
                IconUrl = string.IsNullOrWhiteSpace(iconUrl) ? null : iconUrl.Trim()
            };

            store.Instances.Insert(0, instance);
            await SaveStoreAsync(store, cancellationToken);
            return instance;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> UpdateInstanceAsync(string instanceId, MinecraftInstanceConfiguration configuration, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var existing = store.Instances[index];
            var normalizedConfiguration = NormalizeConfiguration(configuration, instanceId, existing.GameDirectory);
            var updated = existing with
            {
                Name = normalizedConfiguration.Name,
                MinecraftVersion = normalizedConfiguration.MinecraftVersion,
                GameDirectory = normalizedConfiguration.GameDirectory,
                MinimumRamMb = normalizedConfiguration.MinimumRamMb,
                MaximumRamMb = normalizedConfiguration.MaximumRamMb,
                JavaExecutablePath = normalizedConfiguration.JavaExecutablePath,
                JvmArguments = normalizedConfiguration.JvmArguments,
                ScreenWidth = normalizedConfiguration.ScreenWidth,
                ScreenHeight = normalizedConfiguration.ScreenHeight
            };

            if (existing.Type is not (InstanceType.CurseForge or InstanceType.Modrinth))
            {
                updated = ApplyLoaderConfiguration(updated, normalizedConfiguration);
            }

            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> SetInstanceUpdateStateAsync(
        string instanceId,
        bool hasUpdate,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var updated = store.Instances[index] with
            {
                HasUpdate = hasUpdate
            };
            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> SetInstanceSizeAsync(
        string instanceId,
        long sizeBytes,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var updated = store.Instances[index] with
            {
                SizeBytes = Math.Max(0, sizeBytes)
            };
            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> UpdateCurseForgeMetadataAsync(
        string instanceId,
        int curseForgeFileId,
        string curseForgeManifestName,
        int curseForgeRequiredFileCount,
        string? minecraftVersion,
        string? modLoaderVersion,
        bool hasUpdate,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var existing = store.Instances[index];
            var updated = existing with
            {
                MinecraftVersion = string.IsNullOrWhiteSpace(minecraftVersion)
                    ? existing.MinecraftVersion
                    : minecraftVersion.Trim(),
                ModLoaderVersion = string.IsNullOrWhiteSpace(modLoaderVersion)
                    ? existing.ModLoaderVersion
                    : modLoaderVersion.Trim(),
                CurseForgeFileId = Math.Max(0, curseForgeFileId),
                CurseForgeManifestName = string.IsNullOrWhiteSpace(curseForgeManifestName)
                    ? existing.CurseForgeManifestName
                    : curseForgeManifestName.Trim(),
                CurseForgeRequiredFileCount = Math.Max(0, curseForgeRequiredFileCount),
                HasUpdate = hasUpdate
            };

            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> UpdateModrinthMetadataAsync(
        string instanceId,
        string modrinthVersionId,
        string? minecraftVersion,
        string? modLoaderVersion,
        bool hasUpdate,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var existing = store.Instances[index];
            var updated = existing with
            {
                MinecraftVersion = string.IsNullOrWhiteSpace(minecraftVersion)
                    ? existing.MinecraftVersion
                    : minecraftVersion.Trim(),
                ModLoaderVersion = string.IsNullOrWhiteSpace(modLoaderVersion)
                    ? existing.ModLoaderVersion
                    : modLoaderVersion.Trim(),
                ModrinthVersionId = string.IsNullOrWhiteSpace(modrinthVersionId)
                    ? existing.ModrinthVersionId
                    : modrinthVersionId.Trim(),
                HasUpdate = hasUpdate
            };

            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteInstanceAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        string? gameDirectory = null;
        string? iconPath = null;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var existing = store.Instances.FirstOrDefault(instance => instance.Id == instanceId);
            if (existing is null)
            {
                return;
            }

            gameDirectory = existing.GameDirectory;
            iconPath = existing.IconPath;
            store.Instances.RemoveAll(instance => instance.Id == instanceId);
            await SaveStoreAsync(store, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }

        TryDeleteManagedDirectory(gameDirectory, appDataPaths.InstancesDirectory);
        TryDeleteManagedFile(iconPath, appDataPaths.IconsDirectory);
    }

    private static void TryDeleteManagedDirectory(string? path, string managedRoot)
    {
        if (string.IsNullOrWhiteSpace(path) || !IsPathInsideRoot(path, managedRoot))
        {
            return;
        }

        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Registry removal already succeeded; leftover files can be removed manually.
        }
    }

    private static void TryDeleteManagedFile(string? path, string managedRoot)
    {
        if (string.IsNullOrWhiteSpace(path) || !IsPathInsideRoot(path, managedRoot))
        {
            return;
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort icon cleanup.
        }
    }

    private static bool IsPathInsideRoot(string path, string root)
    {
        try
        {
            var fullPath = Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullRoot = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return fullPath.Equals(fullRoot, StringComparison.OrdinalIgnoreCase)
                   || fullPath.StartsWith(
                       fullRoot + Path.DirectorySeparatorChar,
                       StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public async Task<MinecraftInstance> DuplicateInstanceAsync(string instanceId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var source = store.Instances.First(instance => instance.Id == instanceId);
            var copyId = Guid.NewGuid().ToString("N");
            var copy = source with
            {
                Id = copyId,
                Name = $"{source.Name} Copy",
                LastPlayed = null,
                GameDirectory = Path.Combine(appDataPaths.InstancesDirectory, copyId)
            };

            store.Instances.Insert(0, copy);
            await SaveStoreAsync(store, cancellationToken);
            return copy;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> CreateModrinthInstanceAsync(
        MinecraftInstanceConfiguration configuration,
        string? modLoaderVersion,
        string modrinthProjectId,
        string modrinthVersionId,
        string modrinthSlug,
        string? iconUrl = null,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var instanceId = Guid.NewGuid().ToString("N");
            var normalizedConfiguration = NormalizeConfiguration(configuration, instanceId);
            var instance = new MinecraftInstance(
                instanceId,
                normalizedConfiguration.Name,
                InstanceType.Modrinth,
                normalizedConfiguration.MinecraftVersion,
                string.IsNullOrWhiteSpace(modLoaderVersion) ? null : modLoaderVersion.Trim(),
                null,
                null,
                0,
                true,
                false)
            {
                GameDirectory = normalizedConfiguration.GameDirectory,
                MinimumRamMb = normalizedConfiguration.MinimumRamMb,
                MaximumRamMb = normalizedConfiguration.MaximumRamMb,
                JavaExecutablePath = normalizedConfiguration.JavaExecutablePath,
                JvmArguments = normalizedConfiguration.JvmArguments,
                ScreenWidth = normalizedConfiguration.ScreenWidth,
                ScreenHeight = normalizedConfiguration.ScreenHeight,
                ModrinthProjectId = modrinthProjectId.Trim(),
                ModrinthVersionId = modrinthVersionId.Trim(),
                ModrinthSlug = modrinthSlug.Trim(),
                IconUrl = string.IsNullOrWhiteSpace(iconUrl) ? null : iconUrl.Trim()
            };

            store.Instances.Insert(0, instance);
            await SaveStoreAsync(store, cancellationToken);
            return instance;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> RegisterImportedInstanceAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(instance.Id)
            || string.IsNullOrWhiteSpace(instance.Name)
            || string.IsNullOrWhiteSpace(instance.MinecraftVersion)
            || string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            throw new ArgumentException("Imported instance metadata is incomplete.", nameof(instance));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            if (store.Instances.Any(existing => existing.Id == instance.Id))
            {
                throw new InvalidOperationException($"An instance with id '{instance.Id}' already exists.");
            }

            store.Instances.Insert(0, instance);
            await SaveStoreAsync(store, cancellationToken);
            return instance;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> SetInstanceIconUrlAsync(
        string instanceId,
        string? iconUrl,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var updated = store.Instances[index] with
            {
                IconUrl = string.IsNullOrWhiteSpace(iconUrl) ? null : iconUrl.Trim()
            };
            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<MinecraftInstance> SetInstanceIconAsync(
        string instanceId,
        string? iconUrl,
        string? iconPath,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreAsync(cancellationToken);
            var index = store.Instances.FindIndex(instance => instance.Id == instanceId);
            if (index < 0)
            {
                throw new InvalidOperationException($"Instance '{instanceId}' was not found.");
            }

            var existing = store.Instances[index];
            var updated = existing with
            {
                IconUrl = string.IsNullOrWhiteSpace(iconUrl) ? existing.IconUrl : iconUrl.Trim(),
                IconPath = string.IsNullOrWhiteSpace(iconPath) ? existing.IconPath : iconPath.Trim()
            };
            store.Instances[index] = updated;
            await SaveStoreAsync(store, cancellationToken);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<InstanceStoreDocument> LoadStoreAsync(CancellationToken cancellationToken)
    {
        var store = await jsonFileStore.ReadAsync(
            appDataPaths.InstancesFilePath,
            CreateDefaultStore,
            cancellationToken);

        if (store.SchemaVersion <= 0)
        {
            store.SchemaVersion = InstanceStoreDocument.CurrentSchemaVersion;
        }

        return store;
    }

    private Task SaveStoreAsync(InstanceStoreDocument store, CancellationToken cancellationToken)
    {
        store.SchemaVersion = InstanceStoreDocument.CurrentSchemaVersion;
        return jsonFileStore.WriteAsync(appDataPaths.InstancesFilePath, store, cancellationToken);
    }

    private static InstanceStoreDocument CreateDefaultStore() => new();

    private static MinecraftInstance ApplyLoaderConfiguration(
        MinecraftInstance instance,
        MinecraftInstanceConfiguration configuration)
    {
        if (configuration.InstanceType == InstanceType.Vanilla)
        {
            return instance with
            {
                Type = InstanceType.Vanilla,
                ModLoaderVersion = null
            };
        }

        if (configuration.InstanceType is not (InstanceType.Forge or InstanceType.NeoForge or InstanceType.Fabric or InstanceType.Quilt))
        {
            return instance;
        }

        var modLoaderVersion = string.IsNullOrWhiteSpace(configuration.ModLoaderVersion)
            ? instance.ModLoaderVersion
            : configuration.ModLoaderVersion.Trim();

        return instance with
        {
            Type = configuration.InstanceType,
            ModLoaderVersion = modLoaderVersion
        };
    }

    private MinecraftInstanceConfiguration NormalizeConfiguration(
        MinecraftInstanceConfiguration configuration,
        string instanceId,
        string? fallbackGameDirectory = null)
    {
        var name = string.IsNullOrWhiteSpace(configuration.Name)
            ? "New Vanilla Instance"
            : configuration.Name.Trim();

        var version = string.IsNullOrWhiteSpace(configuration.MinecraftVersion)
            ? "latest-release"
            : configuration.MinecraftVersion.Trim();

        var minimumRam = Math.Max(512, configuration.MinimumRamMb);
        var maximumRam = Math.Max(minimumRam, configuration.MaximumRamMb);

        var gameDirectory = string.IsNullOrWhiteSpace(configuration.GameDirectory)
            ? string.IsNullOrWhiteSpace(fallbackGameDirectory)
                ? Path.Combine(appDataPaths.InstancesDirectory, instanceId)
                : fallbackGameDirectory
            : configuration.GameDirectory.Trim();

        return new MinecraftInstanceConfiguration
        {
            Name = name,
            MinecraftVersion = version,
            GameDirectory = gameDirectory,
            MinimumRamMb = minimumRam,
            MaximumRamMb = maximumRam,
            JavaExecutablePath = configuration.JavaExecutablePath?.Trim() ?? string.Empty,
            JvmArguments = configuration.JvmArguments?.Trim() ?? string.Empty,
            ScreenWidth = Math.Max(854, configuration.ScreenWidth),
            ScreenHeight = Math.Max(480, configuration.ScreenHeight),
            InstanceType = configuration.InstanceType,
            ModLoaderVersion = configuration.ModLoaderVersion
        };
    }

    private sealed class InstanceStoreDocument
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        public List<MinecraftInstance> Instances { get; set; } = [];
    }
}

public sealed class SettingsService(
    IJsonFileStore jsonFileStore,
    IAppDataPaths appDataPaths) : ISettingsService
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private LauncherSettings? _cached;

    public async Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cached is not null)
            {
                return Clone(_cached);
            }

            var settings = await jsonFileStore.ReadAsync(
                appDataPaths.SettingsFilePath,
                CreateDefaultSettings,
                cancellationToken);

            _cached = Normalize(settings);
            return Clone(_cached);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var normalized = Normalize(settings);
            await jsonFileStore.WriteAsync(
                appDataPaths.SettingsFilePath,
                normalized,
                cancellationToken);
            _cached = Clone(normalized);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static LauncherSettings Clone(LauncherSettings settings)
    {
        return new LauncherSettings
        {
            SchemaVersion = settings.SchemaVersion,
            ActiveAccountId = settings.ActiveAccountId,
            MinimumRamMb = settings.MinimumRamMb,
            MaximumRamMb = settings.MaximumRamMb,
            JavaExecutablePath = settings.JavaExecutablePath,
            MinecraftDirectory = settings.MinecraftDirectory,
            Theme = settings.Theme,
            Language = settings.Language,
            EnableAutomaticUpdates = settings.EnableAutomaticUpdates,
            UpdateManifestUrl = settings.UpdateManifestUrl,
            CloseLauncherAfterGameStarts = settings.CloseLauncherAfterGameStarts
        };
    }

    private LauncherSettings CreateDefaultSettings()
    {
        return new LauncherSettings
        {
            SchemaVersion = 1,
            MinecraftDirectory = appDataPaths.MinecraftDirectory,
            Theme = "Dark"
        };
    }

    private LauncherSettings Normalize(LauncherSettings settings)
    {
        settings.SchemaVersion = 1;

        if (settings.MinimumRamMb < 512)
        {
            settings.MinimumRamMb = 2048;
        }

        if (settings.MaximumRamMb < settings.MinimumRamMb)
        {
            settings.MaximumRamMb = Math.Max(settings.MinimumRamMb, 4096);
        }

        if (string.IsNullOrWhiteSpace(settings.MinecraftDirectory))
        {
            settings.MinecraftDirectory = appDataPaths.MinecraftDirectory;
        }

        if (string.IsNullOrWhiteSpace(settings.Theme))
        {
            settings.Theme = "Dark";
        }

        if (string.IsNullOrWhiteSpace(settings.Language))
        {
            settings.Language = "English";
        }

        return settings;
    }
}
