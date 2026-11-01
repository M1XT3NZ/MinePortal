using MinePortal.Services.Abstractions.Plugins;

namespace MinePortal.SamplePlugin;

/// <summary>
/// Minimal sample plugin. Build this project and copy <c>MinePortal.SamplePlugin.dll</c>
/// into the MinePortal plugins directory (see Settings → Plugins).
/// </summary>
/// <remarks>
/// Plugins load in-process via a collectible <c>AssemblyLoadContext</c>. They run with the
/// same privileges as the launcher. Enable/disable and unload only isolate lifecycle —
/// this is not an OS security sandbox.
/// </remarks>
public sealed class SamplePlugin : IMinePortalPlugin
{
    public string Id => "mineportal.sample";

    public string Name => "Sample Plugin";

    public string Version => "1.0.0";

    public Task InitializeAsync(IPluginHost host, CancellationToken cancellationToken = default)
    {
        host.Log("SamplePlugin initialized.");
        return Task.CompletedTask;
    }


}
