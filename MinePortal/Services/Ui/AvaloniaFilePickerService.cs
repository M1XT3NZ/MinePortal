using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace MinePortal.Services.Ui;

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

    public async Task<string?> PickOpenFileAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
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
            FileTypeFilter = CreateFileTypes(filters)
        });
        cancellationToken.ThrowIfCancellationRequested();

        return selectedFiles.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<IReadOnlyList<string>> PickOpenFilesAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var storageProvider = GetStorageProvider();
        var selectedFiles = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            SuggestedStartLocation = await TryGetSuggestedFolderAsync(storageProvider, suggestedPath),
            FileTypeFilter = CreateFileTypes(filters)
        });
        cancellationToken.ThrowIfCancellationRequested();

        return selectedFiles
            .Select(file => file.TryGetLocalPath())
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path!)
            .ToList();
    }

    public async Task<string?> PickSaveFileAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string suggestedFileName,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var storageProvider = GetStorageProvider();
        var selectedFile = await storageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            SuggestedStartLocation = await TryGetSuggestedFolderAsync(storageProvider, suggestedPath),
            FileTypeChoices = CreateFileTypes(filters),
            DefaultExtension = filters.FirstOrDefault()?.Patterns.FirstOrDefault()?.TrimStart('*', '.')
        });
        cancellationToken.ThrowIfCancellationRequested();

        return selectedFile?.TryGetLocalPath();
    }

    private static List<FilePickerFileType> CreateFileTypes(IReadOnlyList<FilePickerTypeFilter> filters)
    {
        var types = filters
            .Select(filter => new FilePickerFileType(filter.Name)
            {
                Patterns = filter.Patterns.ToList()
            })
            .ToList();

        types.Add(FilePickerFileTypes.All);
        return types;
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
