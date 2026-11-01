namespace MinePortal.Services.Auth;

/// <summary>Shared redirect matching for MSAL WebView login (unit-testable without a real WebView).</summary>
public static class MsalRedirectMatcher
{
    private static readonly string[] BlockedNavigationSchemes =
    [
        "file",
        "javascript",
        "data",
        "vbscript",
    ];

    private static readonly string[] AllowedMicrosoftLoginHosts =
    [
        "login.live.com",
        "login.microsoftonline.com",
        "login.microsoft.com",
        "login.windows.net",
        "account.live.com",
        "account.microsoft.com",
        "signup.live.com",
        "sisu.xboxlive.com",
        "xsts.auth.xboxlive.com",
        "user.auth.xboxlive.com",
        "device.auth.xboxlive.com",
        "www.xbox.com",
        "xbox.com",
        "account.xbox.com",
        "www.minecraft.net",
        "minecraft.net",
        "api.minecraftservices.com"
    ];

    public static bool IsAllowedAuthorizationNavigation(Uri? uri, Uri? expectedRedirectUri = null)
    {
        if (uri is null)
        {
            return false;
        }

        if (BlockedNavigationSchemes.Any(scheme =>
                string.Equals(uri.Scheme, scheme, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (string.Equals(uri.Scheme, "about", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (expectedRedirectUri is not null && IsRedirectMatch(uri, expectedRedirectUri))
        {
            return true;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var host = uri.Host;
        return AllowedMicrosoftLoginHosts.Any(allowed =>
            host.Equals(allowed, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsRedirectMatch(Uri actualUri, Uri expectedRedirectUri)
    {
        return string.Equals(actualUri.Scheme, expectedRedirectUri.Scheme, StringComparison.OrdinalIgnoreCase)
               && string.Equals(actualUri.Host, expectedRedirectUri.Host, StringComparison.OrdinalIgnoreCase)
               && actualUri.Port == expectedRedirectUri.Port
               && string.Equals(
                   actualUri.AbsolutePath.TrimEnd('/'),
                   expectedRedirectUri.AbsolutePath.TrimEnd('/'),
                   StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryCompleteFromNavigation(
        Uri? requestUri,
        Uri expectedRedirectUri,
        out Uri? completedUri)
    {
        completedUri = null;
        if (requestUri is null || !IsRedirectMatch(requestUri, expectedRedirectUri))
        {
            return false;
        }

        completedUri = requestUri;
        return true;
    }
}
