namespace MinePortal.Services.Abstractions.Ui;

public interface IFilePickerService
{
    Task<string?> PickFolderAsync(
        string title,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<string?> PickExecutableAsync(
        string title,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<string?> PickOpenFileAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> PickOpenFilesAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);

    Task<string?> PickSaveFileAsync(
        string title,
        IReadOnlyList<FilePickerTypeFilter> filters,
        string suggestedFileName,
        string? suggestedPath = null,
        CancellationToken cancellationToken = default);
}

public sealed record FilePickerTypeFilter(string Name, IReadOnlyList<string> Patterns);
