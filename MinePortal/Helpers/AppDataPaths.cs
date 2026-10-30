namespace MinePortal.Helpers;

public interface IAppDataPaths
{
    string RootDirectory { get; }

    string ConfigDirectory { get; }

    string InstancesDirectory { get; }

    string MinecraftDirectory { get; }

    string SettingsFilePath { get; }

    string InstancesFilePath { get; }

    string AccountsFilePath { get; }

    string DownloadHistoryFilePath { get; }

    string PluginsDirectory { get; }

    string IconsDirectory { get; }
}

public sealed class AppDataPaths : IAppDataPaths
{
    public AppDataPaths()
    {
        RootDirectory = ResolveRootDirectory();
        ConfigDirectory = Path.Combine(RootDirectory, "config");
        InstancesDirectory = Path.Combine(RootDirectory, "instances");
        MinecraftDirectory = Path.Combine(RootDirectory, "minecraft");
        PluginsDirectory = Path.Combine(RootDirectory, "plugins");
        IconsDirectory = Path.Combine(RootDirectory, "cache", "icons");
        SettingsFilePath = Path.Combine(ConfigDirectory, "settings.json");
        InstancesFilePath = Path.Combine(InstancesDirectory, "instances.json");
        AccountsFilePath = Path.Combine(ConfigDirectory, "accounts.json");
        DownloadHistoryFilePath = Path.Combine(ConfigDirectory, "download-history.json");
    }

    public string RootDirectory { get; }

    public string ConfigDirectory { get; }

    public string InstancesDirectory { get; }

    public string MinecraftDirectory { get; }

    public string PluginsDirectory { get; }

    public string IconsDirectory { get; }

    public string SettingsFilePath { get; }

    public string InstancesFilePath { get; }

    public string AccountsFilePath { get; }

    public string DownloadHistoryFilePath { get; }

    private static string ResolveRootDirectory()
    {
        var overrideDirectory = Environment.GetEnvironmentVariable("MINEPORTAL_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.GetFullPath(overrideDirectory);
        }

        var applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(applicationData))
        {
            return Path.Combine(applicationData, Constants.ApplicationName);
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Constants.DefaultMinecraftDirectoryName);
    }
}
