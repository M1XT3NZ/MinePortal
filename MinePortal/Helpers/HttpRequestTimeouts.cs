namespace MinePortal.Helpers;

/// <summary>Per-request timeouts used with <see cref="CancellationTokenSource.CancelAfter(TimeSpan)"/>.</summary>
public static class HttpRequestTimeouts
{
    public static readonly TimeSpan RemoteImage = TimeSpan.FromSeconds(20);

    public static readonly TimeSpan UpdateCheck = TimeSpan.FromSeconds(15);

    public static readonly TimeSpan DefaultRequest = TimeSpan.FromSeconds(30);
}
