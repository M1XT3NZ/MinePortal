namespace MinePortal.Services.Abstractions.Plugins;

public interface IPluginHost
{
    IServiceProvider Services { get; }

    PluginSandboxMode Environment { get; }

    void Log(string message);
}
