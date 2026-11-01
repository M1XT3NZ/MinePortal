namespace MinePortal.Helpers;

/// <summary>Per-request timeouts used with <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/>.</summary>
public static class HttpRequestTimeouts
{
    public static readonly TimeSpan RemoteImage = TimeSpan.FromSeconds(20);

    public static readonly TimeSpan UpdateCheck = TimeSpan.FromSeconds(15);

    public static readonly TimeSpan DefaultRequest = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan MarketplaceApi = DefaultRequest;

    public static readonly TimeSpan MinecraftMetadata = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Returns a linked <see cref="CancellationTokenSource"/> that the caller must dispose.
    /// </summary>
    public static CancellationTokenSource CreateLinked(CancellationToken cancellationToken, TimeSpan timeout)
    {
        var source = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : new CancellationTokenSource();
        source.CancelAfter(timeout);
        return source;
    }
}
