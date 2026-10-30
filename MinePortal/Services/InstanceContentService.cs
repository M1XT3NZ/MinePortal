using System.Diagnostics;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class InstanceContentService(IAppDataPaths appDataPaths) : IInstanceContentService
{
    private static readonly string[] DisabledSuffixes = [".disabled", ".off"];

    public string GetGameDirectory(MinecraftInstance instance)
    {
        if (!string.IsNullOrWhiteSpace(instance.GameDirectory))
        {
            return Path.GetFullPath(instance.GameDirectory);
        }

        return Path.Combine(appDataPaths.InstancesDirectory, instance.Id);
    }

    public string GetCategoryDirectory(MinecraftInstance instance, InstanceContentCategory category)
    {
        return Path.Combine(GetGameDirectory(instance), GetCategoryFolderName(category));
    }

    public Task<InstanceContentSnapshot> GetSnapshotAsync(
        MinecraftInstance instance,
        bool includeSizes = true,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => BuildSnapshot(instance, includeSizes, cancellationToken), cancellationToken);
    }

    public Task<InstanceContentSummary> GetSummaryAsync(
        MinecraftInstance instance,
        bool includeSize = true,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => BuildSummary(instance, includeSize, cancellationToken), cancellationToken);
    }

    public Task SetEnabledAsync(
        MinecraftInstance instance,
        InstanceContentItem item,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!item.CanToggle)
        {
            throw new InvalidOperationException("Worlds cannot be enabled or disabled.");
        }

        var root = GetGameDirectory(instance);
        EnsureInside(root, item.FullPath);

        var currentPath = item.FullPath;
        var targetPath = enabled ? StripDisabledSuffix(currentPath) : AppendDisabledSuffix(currentPath);
        if (string.Equals(currentPath, targetPath, StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        if (File.Exists(currentPath))
        {
            if (File.Exists(targetPath) || Directory.Exists(targetPath))
            {
                throw new IOException($"'{Path.GetFileName(targetPath)}' already exists in the content folder.");
            }

            File.Move(currentPath, targetPath);
            return Task.CompletedTask;
        }

        if (Directory.Exists(currentPath))
        {
            if (File.Exists(targetPath) || Directory.Exists(targetPath))
            {
                throw new IOException($"'{Path.GetFileName(targetPath)}' already exists in the content folder.");
            }

            Directory.Move(currentPath, targetPath);
            return Task.CompletedTask;
        }

        throw new FileNotFoundException("The selected content no longer exists on disk.", currentPath);
    }

    public Task DeleteAsync(
        MinecraftInstance instance,
        InstanceContentItem item,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = GetGameDirectory(instance);
        EnsureInside(root, item.FullPath);

        if (File.Exists(item.FullPath))
        {
            File.Delete(item.FullPath);
            return Task.CompletedTask;
        }

        if (Directory.Exists(item.FullPath))
        {
            Directory.Delete(item.FullPath, recursive: true);
            return Task.CompletedTask;
        }

        throw new FileNotFoundException("The selected content no longer exists on disk.", item.FullPath);
    }

    public Task RevealAsync(
        MinecraftInstance instance,
        InstanceContentItem item,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = GetGameDirectory(instance);
        EnsureInside(root, item.FullPath);

        var target = File.Exists(item.FullPath) || Directory.Exists(item.FullPath)
            ? item.FullPath
            : root;

        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo("explorer", $"/select,\"{target}\"") { UseShellExecute = true });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start("open", $"-R \"{target}\"");
            }
            else
            {
                var directory = Directory.Exists(target) ? target : Path.GetDirectoryName(target);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Process.Start("xdg-open", directory);
                }
            }
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"Could not open the file location: {exception.Message}", exception);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ImportFilesAsync(
        MinecraftInstance instance,
        InstanceContentCategory category,
        IReadOnlyList<string> sourcePaths,
        CancellationToken cancellationToken = default)
    {
        if (sourcePaths.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        return Task.Run(
            () => ImportFilesCore(instance, category, sourcePaths, cancellationToken),
            cancellationToken);
    }

    private IReadOnlyList<string> ImportFilesCore(
        MinecraftInstance instance,
        InstanceContentCategory category,
        IReadOnlyList<string> sourcePaths,
        CancellationToken cancellationToken)
    {
        var destinationDirectory = GetCategoryDirectory(instance, category);
        Directory.CreateDirectory(destinationDirectory);

        var importedPaths = new List<string>();
        var invalidPaths = new List<string>();

        foreach (var sourcePath in sourcePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                continue;
            }

            var normalizedSourcePath = Path.GetFullPath(sourcePath.Trim());
            if (!File.Exists(normalizedSourcePath) && !Directory.Exists(normalizedSourcePath))
            {
                invalidPaths.Add(normalizedSourcePath);
                continue;
            }

            var isDirectory = Directory.Exists(normalizedSourcePath);
            if (!IsImportSourceAllowed(category, normalizedSourcePath, isDirectory))
            {
                invalidPaths.Add(normalizedSourcePath);
                continue;
            }

            var entryName = Path.GetFileName(normalizedSourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(entryName))
            {
                invalidPaths.Add(normalizedSourcePath);
                continue;
            }

            var destinationPath = GetUniqueDestinationPath(destinationDirectory, entryName);
            if (isDirectory)
            {
                CopyDirectory(normalizedSourcePath, destinationPath, cancellationToken);
            }
            else
            {
                File.Copy(normalizedSourcePath, destinationPath, overwrite: false);
            }

            importedPaths.Add(destinationPath);
        }

        if (invalidPaths.Count > 0)
        {
            throw new InvalidOperationException(
                $"Could not import {invalidPaths.Count} item(s) into {GetCategoryFolderName(category)}. Unsupported or missing paths: {string.Join(", ", invalidPaths.Take(3))}.");
        }

        return importedPaths;
    }

    private static bool IsImportSourceAllowed(InstanceContentCategory category, string path, bool isDirectory)
    {
        return category switch
        {
            InstanceContentCategory.Mods => !isDirectory && HasExtension(path, ".jar"),
            InstanceContentCategory.ResourcePacks => isDirectory || HasExtension(path, ".zip"),
            InstanceContentCategory.ShaderPacks => isDirectory || HasExtension(path, ".zip"),
            InstanceContentCategory.Worlds => isDirectory,
            _ => false
        };
    }

    private static string GetUniqueDestinationPath(string destinationDirectory, string entryName)
    {
        var destinationPath = Path.Combine(destinationDirectory, entryName);
        if (!File.Exists(destinationPath) && !Directory.Exists(destinationPath))
        {
            return destinationPath;
        }

        var extension = Path.GetExtension(entryName);
        var baseName = string.IsNullOrEmpty(extension)
            ? entryName
            : entryName[..^extension.Length];
        for (var attempt = 1; attempt < 1000; attempt++)
        {
            var candidateName = string.IsNullOrEmpty(extension)
                ? $"{baseName} ({attempt})"
                : $"{baseName} ({attempt}){extension}";
            var candidatePath = Path.Combine(destinationDirectory, candidateName);
            if (!File.Exists(candidatePath) && !Directory.Exists(candidatePath))
            {
                return candidatePath;
            }
        }

        throw new IOException($"Could not find an unused name for '{entryName}' in '{destinationDirectory}'.");
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var sourceFile in Directory.EnumerateFiles(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destinationFile = Path.Combine(destinationDirectory, Path.GetFileName(sourceFile));
            File.Copy(sourceFile, destinationFile, overwrite: false);
        }

        foreach (var sourceSubdirectory in Directory.EnumerateDirectories(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destinationSubdirectory = Path.Combine(destinationDirectory, Path.GetFileName(sourceSubdirectory));
            CopyDirectory(sourceSubdirectory, destinationSubdirectory, cancellationToken);
        }
    }

    private InstanceContentSnapshot BuildSnapshot(
        MinecraftInstance instance,
        bool includeSizes,
        CancellationToken cancellationToken)
    {
        var root = GetGameDirectory(instance);
        if (!Directory.Exists(root))
        {
            return InstanceContentSnapshot.Empty;
        }

        var mods = EnumerateCategory(root, InstanceContentCategory.Mods, includeSizes, cancellationToken);
        var resourcePacks = EnumerateCategory(root, InstanceContentCategory.ResourcePacks, includeSizes, cancellationToken);
        var shaderPacks = EnumerateCategory(root, InstanceContentCategory.ShaderPacks, includeSizes, cancellationToken);
        var worlds = EnumerateCategory(root, InstanceContentCategory.Worlds, includeSizes, cancellationToken);

        return new InstanceContentSnapshot(
            mods,
            resourcePacks,
            shaderPacks,
            worlds,
            includeSizes ? GetDirectorySize(root, cancellationToken) : 0);
    }

    private InstanceContentSummary BuildSummary(
        MinecraftInstance instance,
        bool includeSize,
        CancellationToken cancellationToken)
    {
        var root = GetGameDirectory(instance);
        if (!Directory.Exists(root))
        {
            return InstanceContentSummary.Empty;
        }

        var (enabledMods, disabledMods) = CountMods(root, cancellationToken);
        return new InstanceContentSummary(
            enabledMods,
            disabledMods,
            CountCategoryEntries(root, InstanceContentCategory.ResourcePacks, cancellationToken),
            CountCategoryEntries(root, InstanceContentCategory.ShaderPacks, cancellationToken),
            CountCategoryEntries(root, InstanceContentCategory.Worlds, cancellationToken),
            includeSize ? GetDirectorySize(root, cancellationToken) : 0);
    }

    private static (int Enabled, int Disabled) CountMods(string root, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(root, GetCategoryFolderName(InstanceContentCategory.Mods));
        if (!Directory.Exists(directory))
        {
            return (0, 0);
        }

        var enabled = 0;
        var disabled = 0;
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Directory.Exists(entry) || !IsCategoryEntry(InstanceContentCategory.Mods, entry, isDirectory: false))
                {
                    continue;
                }

                if (HasDisabledSuffix(Path.GetFileName(entry)))
                {
                    disabled++;
                }
                else
                {
                    enabled++;
                }
            }
        }
        catch
        {
            return (0, 0);
        }

        return (enabled, disabled);
    }

    private static int CountCategoryEntries(
        string root,
        InstanceContentCategory category,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(root, GetCategoryFolderName(category));
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        var count = 0;
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var isDirectory = Directory.Exists(entry);
                if (IsCategoryEntry(category, entry, isDirectory))
                {
                    count++;
                }
            }
        }
        catch
        {
            return 0;
        }

        return count;
    }

    private static IReadOnlyList<InstanceContentItem> EnumerateCategory(
        string root,
        InstanceContentCategory category,
        bool includeSizes,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(root, GetCategoryFolderName(category));
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var items = new List<InstanceContentItem>();
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(directory);
        }
        catch
        {
            return [];
        }

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var isDirectory = Directory.Exists(entry);
            if (!IsCategoryEntry(category, entry, isDirectory))
            {
                continue;
            }

            var fileName = Path.GetFileName(entry);
            var isEnabled = !HasDisabledSuffix(fileName);
            var displayName = BuildDisplayName(fileName, isDirectory);
            var size = includeSizes
                ? isDirectory ? GetDirectorySize(entry, cancellationToken) : GetFileSize(entry)
                : 0;

            items.Add(new InstanceContentItem(
                displayName,
                fileName,
                entry,
                category,
                size,
                isEnabled,
                isDirectory));
        }

        return items
            .OrderByDescending(item => item.IsEnabled)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static bool IsCategoryEntry(InstanceContentCategory category, string path, bool isDirectory)
    {
        return category switch
        {
            InstanceContentCategory.Mods => !isDirectory && HasExtension(path, ".jar"),
            InstanceContentCategory.ResourcePacks => isDirectory || HasExtension(path, ".zip"),
            InstanceContentCategory.ShaderPacks => isDirectory || HasExtension(path, ".zip"),
            InstanceContentCategory.Worlds => isDirectory,
            _ => false
        };
    }

    private static string BuildDisplayName(string fileName, bool isDirectory)
    {
        var name = StripDisabledSuffix(fileName);
        if (isDirectory)
        {
            return name;
        }

        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return name[..^4];
        }

        if (name.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
        {
            return name[..^4];
        }

        return name;
    }

    private static string GetCategoryFolderName(InstanceContentCategory category)
    {
        return category switch
        {
            InstanceContentCategory.Mods => "mods",
            InstanceContentCategory.ResourcePacks => "resourcepacks",
            InstanceContentCategory.ShaderPacks => "shaderpacks",
            InstanceContentCategory.Worlds => "saves",
            _ => string.Empty
        };
    }

    private static bool HasExtension(string path, string extension)
    {
        var withoutDisabled = StripDisabledSuffix(path);
        return withoutDisabled.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasDisabledSuffix(string fileName)
    {
        return DisabledSuffixes.Any(suffix => fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    private static string StripDisabledSuffix(string path)
    {
        foreach (var suffix in DisabledSuffixes)
        {
            if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return path[..^suffix.Length];
            }
        }

        return path;
    }

    private static string AppendDisabledSuffix(string path)
    {
        return $"{path}{DisabledSuffixes[0]}";
    }

    private static long GetFileSize(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch
        {
            return 0;
        }
    }

    private static long GetDirectorySize(string directory, CancellationToken cancellationToken)
    {
        long total = 0;
        var pending = new Stack<string>();
        pending.Push(directory);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(current);
            }
            catch
            {
                continue;
            }

            foreach (var file in files)
            {
                total += GetFileSize(file);
            }

            IEnumerable<string> childDirectories;
            try
            {
                childDirectories = Directory.EnumerateDirectories(current);
            }
            catch
            {
                continue;
            }

            foreach (var childDirectory in childDirectories)
            {
                pending.Push(childDirectory);
            }
        }

        return total;
    }

    private static void EnsureInside(string rootDirectory, string candidatePath)
    {
        var normalizedRoot = Path.GetFullPath(rootDirectory);
        if (!normalizedRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            normalizedRoot += Path.DirectorySeparatorChar;
        }

        var normalizedCandidate = Path.GetFullPath(candidatePath);
        if (!normalizedCandidate.StartsWith(normalizedRoot, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The selected content is outside of the instance folder.");
        }
    }
}
