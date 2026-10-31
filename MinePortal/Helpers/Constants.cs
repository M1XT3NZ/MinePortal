using System.Reflection;

namespace MinePortal.Helpers;

public static class Constants
{
    public const string ApplicationName = "MinePortal";

    public static string ApplicationVersion { get; } = ResolveApplicationVersion();

    public const string DefaultMinecraftDirectoryName = ".mineportal";

    public const string SupportUrl = "https://github.com/M1XT3NZ/MinePortal/discussions";

    // GitHub-hosted feed from updates/latest.json on main. Override via Settings.UpdateManifestUrl.
    public const string DefaultUpdateManifestUrl =
        "https://raw.githubusercontent.com/M1XT3NZ/MinePortal/main/updates/latest.json";

    private static string ResolveApplicationVersion()
    {
        var informational = typeof(Constants).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            var plusIndex = informational.IndexOf('+');
            return plusIndex > 0 ? informational[..plusIndex] : informational;
        }

        var version = typeof(Constants).Assembly.GetName().Version;
        return version is null ? "0.1.0" : version.ToString(3);
    }
}
