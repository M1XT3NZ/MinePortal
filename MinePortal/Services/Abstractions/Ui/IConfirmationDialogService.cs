namespace MinePortal.Services.Abstractions.Ui;

public interface IConfirmationDialogService
{
    Task<bool> ConfirmInstanceDeletionAsync(string instanceName, CancellationToken cancellationToken = default);

    Task<bool> ConfirmContentDeletionAsync(
        string itemName,
        string instanceName,
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmDiscardInstanceChangesAsync(
        string instanceName,
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmPackUpdateAsync(
        PackUpdatePreview preview,
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmActionAsync(
        string title,
        string heading,
        string message,
        string confirmLabel = "Continue",
        bool destructive = false,
        CancellationToken cancellationToken = default);
}
