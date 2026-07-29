using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using MinePortal.Views;

namespace MinePortal.Services;

public sealed class ConfirmationDialogService : IConfirmationDialogService
{
    public async Task<bool> ConfirmInstanceDeletionAsync(string instanceName, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("A confirmation dialog cannot be opened before the main window is available.");

        var dialog = new ConfirmInstanceDeletionWindow(instanceName);
        return await dialog.ShowDialog<bool>(owner);
    }
}
