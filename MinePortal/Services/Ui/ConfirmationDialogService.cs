using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using MinePortal.Models;
using MinePortal.Views;

namespace MinePortal.Services;

public sealed class ConfirmationDialogService : IConfirmationDialogService
{
    public async Task<bool> ConfirmInstanceDeletionAsync(string instanceName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dialog = new ConfirmInstanceDeletionWindow(instanceName);
        return await ShowAsync(dialog);
    }

    public async Task<bool> ConfirmContentDeletionAsync(
        string itemName,
        string instanceName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dialog = new ConfirmActionWindow(
            "Delete content",
            $"Delete {itemName}?",
            $"The file will be removed from {instanceName} permanently. This cannot be undone.",
            "Delete",
            destructive: true);
        return await ShowAsync(dialog);
    }

    public async Task<bool> ConfirmDiscardInstanceChangesAsync(
        string instanceName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dialog = new ConfirmActionWindow(
            "Discard changes",
            "Discard unsaved changes?",
            $"Your pending changes to {instanceName} will be lost.",
            "Discard changes",
            destructive: true);
        return await ShowAsync(dialog);
    }

    public async Task<bool> ConfirmPackUpdateAsync(
        PackUpdatePreview preview,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dialog = new PackUpdateWindow(preview);
        return await ShowAsync(dialog);
    }

    public async Task<bool> ConfirmActionAsync(
        string title,
        string heading,
        string message,
        string confirmLabel = "Continue",
        bool destructive = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dialog = new ConfirmActionWindow(title, heading, message, confirmLabel, destructive);
        return await ShowAsync(dialog);
    }

    private static async Task<bool> ShowAsync(Window dialog)
    {
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("A confirmation dialog cannot be opened before the main window is available.");

        return await dialog.ShowDialog<bool>(owner);
    }
}
