using System.Reflection;
using System.Runtime.Loader;
using MinePortal.Helpers;
using MinePortal.Models;

namespace MinePortal.Services;

public sealed class PluginService(IAppDataPaths appDataPaths, IServiceProvider serviceProvider) : IPluginService, IPluginHost
{
    private readonly List<LoadedPluginInfo> _loadedPlugins = [];
    private readonly List<string> _logs = [];

    public IReadOnlyList<LoadedPluginInfo> LoadedPlugins => _loadedPlugins;

    public string PluginsDirectory => appDataPaths.PluginsDirectory;

    public IServiceProvider Services => serviceProvider;

    public IReadOnlyList<string> Logs => _logs;

    public void Log(string message)
    {
        _logs.Add($"{DateTimeOffset.Now:t} {message}");
        if (_logs.Count > 200)
        {
            _logs.RemoveAt(0);
        }
    }

    public async Task LoadPluginsAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(PluginsDirectory);
        _loadedPlugins.Clear();
        _logs.Clear();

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
            try
            {
                var alc = new AssemblyLoadContext(
                    $"MinePortalPlugin:{Path.GetFileNameWithoutExtension(fullPath)}",
                    isCollectible: true);
                var assembly = alc.LoadFromAssemblyPath(fullPath);
                var pluginTypes = assembly.GetTypes()
                    .Where(type => typeof(IMinePortalPlugin).IsAssignableFrom(type)
                                   && type is { IsAbstract: false, IsInterface: false })
                    .ToList();

                if (pluginTypes.Count == 0)
                {
                    _loadedPlugins.Add(new LoadedPluginInfo(
                        Path.GetFileNameWithoutExtension(fullPath),
                        Path.GetFileName(fullPath),
                        "—",
                        fullPath,
                        "Skipped",
                        "No IMinePortalPlugin implementation found."));
                    continue;
                }

                foreach (var pluginType in pluginTypes)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Activator.CreateInstance(pluginType) is not IMinePortalPlugin plugin)
                    {
                        continue;
                    }

                    await plugin.InitializeAsync(this, cancellationToken);
                    _loadedPlugins.Add(new LoadedPluginInfo(
                        plugin.Id,
                        plugin.Name,
                        plugin.Version,
                        fullPath,
                        "Loaded"));
                    Log($"Loaded plugin {plugin.Name} {plugin.Version}.");
                }
            }
            catch (ReflectionTypeLoadException exception)
            {
                var detail = string.Join("; ", exception.LoaderExceptions.Select(error => error?.Message).Where(message => !string.IsNullOrWhiteSpace(message)));
                AddFailure(fullPath, detail);
            }
            catch (Exception exception)
            {
                AddFailure(fullPath, exception.Message);
            }
        }
    }

    private void AddFailure(string assemblyPath, string message)
    {
        _loadedPlugins.Add(new LoadedPluginInfo(
            Path.GetFileNameWithoutExtension(assemblyPath),
            Path.GetFileName(assemblyPath),
            "—",
            assemblyPath,
            "Failed",
            message));
        Log($"Failed to load {Path.GetFileName(assemblyPath)}: {message}");
    }
}
