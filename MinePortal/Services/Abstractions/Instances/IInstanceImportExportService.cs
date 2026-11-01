namespace MinePortal.Services.Abstractions.Instances;

public interface IInstanceImportExportService
{
    Task ExportAsync(MinecraftInstance instance, string destinationPath, CancellationToken cancellationToken = default);

    Task ExportPlainGameDirectoryAsync(
        MinecraftInstance instance,
        string destinationPath,
        CancellationToken cancellationToken = default);

    Task<MinecraftInstance> ImportAsync(string archivePath, CancellationToken cancellationToken = default);

    Task<MinecraftInstance> ImportFromPrismFolderAsync(string folderPath, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MinecraftInstance>> ImportFromPrismInstancesRootAsync(
        string folderPath,
        CancellationToken cancellationToken = default);

    Task ExportToPrismFolderAsync(
        MinecraftInstance instance,
        string destinationFolder,
        CancellationToken cancellationToken = default);
}
