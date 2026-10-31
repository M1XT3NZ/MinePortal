using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using MinePortal.Models;
using MinePortal.ViewModels;
using MinePortal.Views;

namespace MinePortal.Services;

public sealed class ModpackInstallDialogService(IFilePickerService filePickerService)
    : IModpackInstallDialogService
{
    public async Task<ModpackInstallOptions?> ShowAsync(
        Modpack modpack,
        IReadOnlyList<ModpackFileVersion> versions,
        LauncherSettings settings,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("The install dialog cannot open before the main window is available.");
        var viewModel = new ModpackInstallDialogViewModel(modpack, versions, settings, filePickerService);
        var dialog = new ModpackInstallWindow(viewModel);
        return await dialog.ShowDialog<ModpackInstallOptions?>(owner);
    }

    public async Task ShowOverviewAsync(
        string packName,
        string? summary,
        string htmlDocument,
        string? websiteUrl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                    ?? throw new InvalidOperationException("The overview dialog cannot open before the main window is available.");
        var dialog = new PackOverviewWindow(
            $"{packName} · Overview",
            packName,
            summary,
            htmlDocument,
            websiteUrl);
        await dialog.ShowDialog(owner);
    }
}
