using System.Reflection;

namespace MinePortal.Helpers;

public static class Constants
{
    public const string ApplicationName = "MinePortal";

    public static string ApplicationVersion { get; } = ResolveApplicationVersion();

    public const string DefaultMinecraftDirectoryName = ".mineportal";
    public const string SupportUrl = "https://mineportal.local";
    // Placeholder until a real hosted feed exists. Override via Settings.UpdateManifestUrl.
    public const string DefaultUpdateManifestUrl = "https://mineportal.local/updates/latest.json";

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
