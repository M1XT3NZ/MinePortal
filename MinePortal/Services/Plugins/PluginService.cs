using System.Reflection;
using System.Runtime.Loader;
using MinePortal.Helpers;

namespace MinePortal.Services.Plugins;

public sealed class PluginService(
    IAppDataPaths appDataPaths,
    IServiceProvider serviceProvider,
    ISettingsService settingsService) : IPluginService, IPluginHost
{
    private readonly List<LoadedPluginInfo> _loadedPlugins = [];
    private readonly List<string> _logs = [];
    private readonly List<LoadedPluginRuntime> _runtimes = [];
    private readonly object _gate = new();
    private IPluginSandbox _sandbox = new InProcessPluginSandbox();

    public IReadOnlyList<LoadedPluginInfo> LoadedPlugins
    {
        get
        {
            lock (_gate)
            {
                return _loadedPlugins.ToList();
            }
        }
    }

    public string PluginsDirectory => appDataPaths.PluginsDirectory;

    public IServiceProvider Services => serviceProvider;

    public PluginSandboxMode Environment => _sandbox.Mode;

    public PluginSandboxMode SandboxMode => _sandbox.Mode;

    public string SandboxStatusMessage => _sandbox.StatusMessage;

    public IReadOnlyList<string> Logs
    {
        get
        {
            lock (_gate)
            {
                return _logs.ToList();
            }
        }
    }

    public void Log(string message)
    {
        lock (_gate)
        {
            _logs.Add($"{DateTimeOffset.Now:t} {message}");
            while (_logs.Count > 200)
            {
                _logs.RemoveAt(0);
            }
        }
    }

    public async Task LoadPluginsAsync(CancellationToken cancellationToken = default)
    {
        await UnloadPluginsAsync(cancellationToken);

        Directory.CreateDirectory(PluginsDirectory);

        var settings = await settingsService.LoadAsync(cancellationToken);
        _sandbox = CreateSandbox(settings.PluginSandboxMode);
        if (!_sandbox.AllowsPluginLoad)
        {
            Log(_sandbox.StatusMessage);
            return;
        }

        Log("Scanning plugins directory.");
        var disabled = new HashSet<string>(
            settings.DisabledPluginIds ?? [],
            StringComparer.OrdinalIgnoreCase);

        var assemblies = Directory.EnumerateFiles(PluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly).ToList();
        if (assemblies.Count == 0)
        {
            Log("No plugin assemblies found.");
            return;
        }

        foreach (var assemblyPath in assemblies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fullPath = Path.GetFullPath(assemblyPath);
            AssemblyLoadContext? alc = null;
            try
            {
                alc = new AssemblyLoadContext(
                    $"MinePortalPlugin:{Path.GetFileNameWithoutExtension(fullPath)}",
                    isCollectible: true);
                var assembly = alc.LoadFromAssemblyPath(fullPath);
                var pluginTypes = assembly.GetTypes()
                    .Where(type => typeof(IMinePortalPlugin).IsAssignableFrom(type)
                                   && type is { IsAbstract: false, IsInterface: false })
                    .ToList();

                if (pluginTypes.Count == 0)
                {
                    AddEntry(new LoadedPluginInfo(
                        Path.GetFileNameWithoutExtension(fullPath),
                        Path.GetFileName(fullPath),
                        "—",
                        fullPath,
                        "Skipped",
                        "No IMinePortalPlugin implementation found.",
                        IsEnabled: false));
                    UnloadContext(alc);
                    continue;
                }

                foreach (var pluginType in pluginTypes)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Activator.CreateInstance(pluginType) is not IMinePortalPlugin plugin)
                    {
                        continue;
                    }

                    var enabled = !disabled.Contains(plugin.Id);
                    if (!enabled)
                    {
                        AddEntry(new LoadedPluginInfo(
                            plugin.Id,
                            plugin.Name,
                            plugin.Version,
                            fullPath,
                            "Disabled",
                            IsEnabled: false));
                        Log($"Skipped disabled plugin {plugin.Name} ({plugin.Id}).");
                        continue;
                    }

                    var host = new PluginHostContext(serviceProvider, Log, _sandbox.Mode);
                    await plugin.InitializeAsync(host, cancellationToken);
                    var loadContext = alc
                        ?? throw new InvalidOperationException("Plugin load context was unexpectedly released.");
                    AddEntry(new LoadedPluginInfo(
                        plugin.Id,
                        plugin.Name,
                        plugin.Version,
                        fullPath,
                        "Loaded",
                        IsEnabled: true));
                    lock (_gate)
                    {
                        _runtimes.Add(new LoadedPluginRuntime(plugin.Id, plugin, loadContext));
                    }

                    alc = null; // owned by runtime until unload
                    Log($"Loaded plugin {plugin.Name} {plugin.Version}.");
                }

                if (alc is not null)
                {
                    // Types found but none stayed enabled / initialized — free the context.
                    UnloadContext(alc);
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                UnloadContext(alc);
                var detail = string.Join(
                    "; ",
                    exception.LoaderExceptions.Select(error => error?.Message).Where(message => !string.IsNullOrWhiteSpace(message)));
                AddFailure(fullPath, detail);
            }
            catch (Exception exception)
            {
                UnloadContext(alc);
                AddFailure(fullPath, exception.Message);
            }
        }
    }

    public Task UnloadPluginsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        List<LoadedPluginRuntime> runtimes;
        lock (_gate)
        {
            runtimes = _runtimes.ToList();
            _runtimes.Clear();
            _loadedPlugins.Clear();
        }

        foreach (var runtime in runtimes)
        {
            try
            {
                UnloadContext(runtime.LoadContext);
                Log($"Unloaded plugin {runtime.Id}.");
            }
            catch (Exception exception)
            {
                Log($"Failed to unload plugin {runtime.Id}: {exception.Message}");
            }
        }

        return Task.CompletedTask;
    }

    public async Task SetPluginEnabledAsync(
        string pluginId,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            throw new ArgumentException("Plugin id is required.", nameof(pluginId));
        }

        var settings = await settingsService.LoadAsync(cancellationToken);
        settings.DisabledPluginIds ??= [];
        var disabled = settings.DisabledPluginIds;
        var wasDisabled = disabled.Contains(pluginId, StringComparer.OrdinalIgnoreCase);
        if (enabled && wasDisabled)
        {
            disabled.RemoveAll(id => string.Equals(id, pluginId, StringComparison.OrdinalIgnoreCase));
            await settingsService.SaveAsync(settings, cancellationToken);
            Log($"Enabled plugin {pluginId}.");
            await LoadPluginsAsync(cancellationToken);
            return;
        }

        if (!enabled && !wasDisabled)
        {
            disabled.Add(pluginId);
            await settingsService.SaveAsync(settings, cancellationToken);
            Log($"Disabled plugin {pluginId}.");
            await LoadPluginsAsync(cancellationToken);
        }
    }

    public async Task SetSandboxModeAsync(
        PluginSandboxMode mode,
        CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.LoadAsync(cancellationToken);
        settings.PluginSandboxMode = mode;
        await settingsService.SaveAsync(settings, cancellationToken);
        _sandbox = CreateSandbox(mode);
        Log($"Plugin sandbox set to {mode}.");
        await LoadPluginsAsync(cancellationToken);
    }

    private static IPluginSandbox CreateSandbox(PluginSandboxMode mode) =>
        mode == PluginSandboxMode.IsolatedProcess
            ? new IsolatedPluginSandbox()
            : new InProcessPluginSandbox();

    private void AddFailure(string assemblyPath, string message)
    {
        AddEntry(new LoadedPluginInfo(
            Path.GetFileNameWithoutExtension(assemblyPath),
            Path.GetFileName(assemblyPath),
            "—",
            assemblyPath,
            "Failed",
            message,
            IsEnabled: false));
        Log($"Failed to load {Path.GetFileName(assemblyPath)}: {message}");
    }

    private void AddEntry(LoadedPluginInfo info)
    {
        lock (_gate)
        {
            _loadedPlugins.Add(info);
        }
    }

    private static void UnloadContext(AssemblyLoadContext? context)
    {
        if (context is null)
        {
            return;
        }

        try
        {
            context.Unload();
        }
        catch
        {
            // Collectible unload is best-effort.
        }
    }

    private sealed record LoadedPluginRuntime(
        string Id,
        IMinePortalPlugin Plugin,
        AssemblyLoadContext LoadContext);
}
