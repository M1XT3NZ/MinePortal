namespace MinePortal.Helpers;

public static class InstanceManagedFilesPruner
{
    public static void PruneRemovedSnapshotFiles(
        string instanceDirectory,
        IReadOnlyList<string>? previousRelativePaths,
        IReadOnlySet<string> nextRelativePaths,
        CancellationToken cancellationToken)
    {
        if (previousRelativePaths is null || previousRelativePaths.Count == 0)
        {
            return;
        }

        var instanceFullPath = Path.GetFullPath(instanceDirectory);
        if (!instanceFullPath.EndsWith(Path.DirectorySeparatorChar))
        {
            instanceFullPath += Path.DirectorySeparatorChar;
        }

        foreach (var previousFile in previousRelativePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(previousFile))
            {
                continue;
            }

            var normalized = NormalizeRelativePath(previousFile);
            if (nextRelativePaths.Contains(normalized))
            {
                continue;
            }

            var candidatePath = Path.GetFullPath(
                Path.Combine(instanceDirectory, normalized.Replace('/', Path.DirectorySeparatorChar)));
            if (!candidatePath.StartsWith(instanceFullPath, StringComparison.OrdinalIgnoreCase)
                || !File.Exists(candidatePath))
            {
                continue;
            }

            File.Delete(candidatePath);
        }
    }

    public static string NormalizeRelativePath(string relativePath) =>
        relativePath.Replace('\\', '/').TrimStart('/');
}
