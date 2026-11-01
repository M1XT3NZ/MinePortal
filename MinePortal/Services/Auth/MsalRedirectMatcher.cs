namespace MinePortal.Services;

/// <summary>Shared redirect matching for MSAL WebView login (unit-testable without a real WebView).</summary>
public static class MsalRedirectMatcher
{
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
