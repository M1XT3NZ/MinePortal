namespace MinePortal.Services.Abstractions.Plugins;

public interface IPluginService
{
    IReadOnlyList<LoadedPluginInfo> LoadedPlugins { get; }

    IReadOnlyList<string> Logs { get; }

    PluginSandboxMode SandboxMode { get; }

    string SandboxStatusMessage { get; }

    Task LoadPluginsAsync(CancellationToken cancellationToken = default);

    Task UnloadPluginsAsync(CancellationToken cancellationToken = default);

    Task SetPluginEnabledAsync(string pluginId, bool enabled, CancellationToken cancellationToken = default);

    Task SetSandboxModeAsync(PluginSandboxMode mode, CancellationToken cancellationToken = default);

    string PluginsDirectory { get; }
}
