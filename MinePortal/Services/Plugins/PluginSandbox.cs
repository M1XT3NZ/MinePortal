
namespace MinePortal.Services.Plugins;

public interface IPluginSandbox
{
    PluginSandboxMode Mode { get; }

    bool AllowsPluginLoad { get; }

    string StatusMessage { get; }
}

public sealed class InProcessPluginSandbox : IPluginSandbox
{
    public PluginSandboxMode Mode => PluginSandboxMode.InProcess;

    public bool AllowsPluginLoad => true;

    public string StatusMessage =>
        "Plugins run in-process with host privileges; enable/disable only isolates load lifecycle.";
}

public sealed class IsolatedPluginSandbox : IPluginSandbox
{
    public PluginSandboxMode Mode => PluginSandboxMode.IsolatedProcess;

    public bool AllowsPluginLoad => false;

    public string StatusMessage =>
        "OS process isolation is experimental; plugins disabled until host ships.";
}

/// <summary>
/// Host surface passed into plugins. IsolatedProcess never constructs this for live plugins;
/// <see cref="Services"/> still refuses elevated use if a plugin is initialized in that mode.
/// </summary>
public sealed class PluginHostContext(
    IServiceProvider services,
    Action<string> log,
    PluginSandboxMode environment) : IPluginHost
{
    public IServiceProvider Services
    {
        get
        {
            RefuseIfIsolated();
            return services;
        }
    }

    public PluginSandboxMode Environment { get; } = environment;

    public void Log(string message)
    {
        RefuseIfIsolated();
        log(message);
    }

    private void RefuseIfIsolated()
    {
        if (Environment == PluginSandboxMode.IsolatedProcess)
        {
            throw new InvalidOperationException(
                "IsolatedProcess sandbox refuses plugin host access until the OS process host ships.");
        }
    }
}
