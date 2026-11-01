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

    /// <summary>
    /// Production Azure AD public client id for Minecraft Microsoft login (Xbox Live / Minecraft services).
    /// This is a public native-client id, not a secret.
    /// </summary>
    public const string ProductionMicrosoftClientId = "411e4d44-6db4-4184-a6d1-0df8f236cb3b";

    /// <summary>Primary env override for MSAL client id (local dev, CI, alternate app registrations).</summary>
    public const string MsalClientIdEnvironmentVariable = "MINEPORTAL_MSAL_CLIENT_ID";

    /// <summary>Legacy alias for <see cref="MsalClientIdEnvironmentVariable"/>.</summary>
    public const string MicrosoftClientIdEnvironmentVariable = "MINEPORTAL_MICROSOFT_CLIENT_ID";

    /// <summary>
    /// Resolves the Microsoft OAuth public client id: env override when set, otherwise
    /// <see cref="ProductionMicrosoftClientId"/>.
    /// </summary>
    public static string ResolveMicrosoftClientId()
    {
        foreach (var variable in new[] { MsalClientIdEnvironmentVariable, MicrosoftClientIdEnvironmentVariable })
        {
            var value = Environment.GetEnvironmentVariable(variable)?.Trim();
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return ProductionMicrosoftClientId;
    }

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
