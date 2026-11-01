using MinePortal.Helpers;

namespace MinePortal.Tests.Helpers;

public sealed class InstanceManagedFilesPrunerTests : IDisposable
{
    private readonly string _tempDirectory =
        Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    public InstanceManagedFilesPrunerTests()
    {
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void PruneRemovedSnapshotFiles_DeletesFilesMissingFromNextSnapshot()
    {
        var keep = Path.Combine(_tempDirectory, "mods", "keep.jar");
        var remove = Path.Combine(_tempDirectory, "mods", "gone.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(keep)!);
        File.WriteAllText(keep, "keep");
        File.WriteAllText(remove, "gone");

        InstanceManagedFilesPruner.PruneRemovedSnapshotFiles(
            _tempDirectory,
            ["mods/keep.jar", "mods/gone.jar"],
            new HashSet<string>(["mods/keep.jar"], StringComparer.OrdinalIgnoreCase),
            CancellationToken.None);

        Assert.True(File.Exists(keep));
        Assert.False(File.Exists(remove));
    }

    [Fact]
    public void PruneRemovedSnapshotFiles_IgnoresEmptyPreviousSnapshot()
    {
        var file = Path.Combine(_tempDirectory, "mods", "keep.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "keep");

        InstanceManagedFilesPruner.PruneRemovedSnapshotFiles(
            _tempDirectory,
            previousRelativePaths: null,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            CancellationToken.None);

        Assert.True(File.Exists(file));
    }

    [Fact]
    public void PruneRemovedSnapshotFiles_DoesNotEscapeInstanceDirectory()
    {
        var outside = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", $"outside-{Guid.NewGuid():N}.txt");
        File.WriteAllText(outside, "secret");
        try
        {
            InstanceManagedFilesPruner.PruneRemovedSnapshotFiles(
                _tempDirectory,
                [$"../{Path.GetFileName(outside)}"],
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                CancellationToken.None);

            Assert.True(File.Exists(outside));
        }
        finally
        {
            if (File.Exists(outside))
            {
                File.Delete(outside);
            }
        }
    }

    [Fact]
    public void NormalizeRelativePath_ConvertsBackslashesAndTrimsSlash()
    {
        Assert.Equal("mods/a.jar", InstanceManagedFilesPruner.NormalizeRelativePath(@"\mods\a.jar"));
    }

    [Fact]
    public void PruneRemovedSnapshotFiles_RespectsCancellation()
    {
        var file = Path.Combine(_tempDirectory, "mods", "gone.jar");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "gone");
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            InstanceManagedFilesPruner.PruneRemovedSnapshotFiles(
                _tempDirectory,
                ["mods/gone.jar"],
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                cancellationSource.Token));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
