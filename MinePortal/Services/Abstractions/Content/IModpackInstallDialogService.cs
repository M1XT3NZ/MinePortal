namespace MinePortal.Services.Abstractions.Content;

public interface IModpackInstallDialogService
{
    Task<ModpackInstallOptions?> ShowAsync(
        Modpack modpack,
        IReadOnlyList<ModpackFileVersion> versions,
        LauncherSettings settings,
        CancellationToken cancellationToken = default);

    Task ShowOverviewAsync(
        string packName,
        string? summary,
        string htmlDocument,
        string? websiteUrl,
        CancellationToken cancellationToken = default);
}
