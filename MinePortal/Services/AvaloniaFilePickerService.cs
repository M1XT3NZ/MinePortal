using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace MinePortal.Services;

public sealed class AvaloniaFilePickerService : IFilePickerService
{
    public async Task<string?> PickFolderAsync(
        string title,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var storageProvider = GetStorageProvider();
        var selectedFolders = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await TryGetSuggestedFolderAsync(storageProvider, suggestedPath)
        });
        cancellationToken.ThrowIfCancellationRequested();

        return selectedFolders.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> PickExecutableAsync(
        string title,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var storageProvider = GetStorageProvider();
        var selectedFiles = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = await TryGetSuggestedFolderAsync(storageProvider, suggestedPath),
            FileTypeFilter =
            [
                new FilePickerFileType("Java executables")
                {
                    Patterns = ["java", "javaw", "java.exe", "javaw.exe", "*.exe"]
                },
                FilePickerFileTypes.All
            ]
        });
        cancellationToken.ThrowIfCancellationRequested();

        return selectedFiles.FirstOrDefault()?.TryGetLocalPath();
    }

    private static IStorageProvider GetStorageProvider()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop ||
            desktop.MainWindow is not TopLevel topLevel)
        {
            throw new InvalidOperationException("A file picker cannot be opened before the main window is available.");
        }

        return topLevel.StorageProvider;
    }

    private static async Task<IStorageFolder?> TryGetSuggestedFolderAsync(
        IStorageProvider storageProvider,
        string? suggestedPath)
    {
        if (string.IsNullOrWhiteSpace(suggestedPath))
        {
            return null;
        }

        var directoryPath = Directory.Exists(suggestedPath)
            ? suggestedPath
            : Path.GetDirectoryName(suggestedPath);

        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return null;
        }

        return await storageProvider.TryGetFolderFromPathAsync(new Uri(directoryPath));
    }
}
