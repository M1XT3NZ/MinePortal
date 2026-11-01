namespace MinePortal.Services.Abstractions.Plugins;

public interface IMinePortalPlugin
{
    string Id { get; }

    string Name { get; }

    string Version { get; }

    Task InitializeAsync(IPluginHost host, CancellationToken cancellationToken = default);
}
