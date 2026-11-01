namespace MinePortal.Services.Abstractions.Instances;

public interface IInstanceServerListService
{
    Task<IReadOnlyList<InstanceServerEntry>> GetServersAsync(
        MinecraftInstance instance,
        CancellationToken cancellationToken = default);

    Task SaveServersAsync(
        MinecraftInstance instance,
        IReadOnlyList<InstanceServerEntry> servers,
        CancellationToken cancellationToken = default);
}
