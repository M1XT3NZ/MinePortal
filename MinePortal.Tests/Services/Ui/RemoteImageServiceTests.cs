using System.Net;
using MinePortal.Helpers;

namespace MinePortal.Tests.Services.Ui;

public sealed class RemoteImageServiceTests : IDisposable
{
    private static readonly byte[] MinimalPng =
        Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MinePortal.Tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task LoadAsync_ReturnsNullForInvalidUrl()
    {
        using var service = new RemoteImageService(new HttpClient(new StubHandler((_, _) => Task.FromResult(SuccessImage()))));

        var image = await service.LoadAsync("not-a-url");

        Assert.Null(image);
    }

    [Fact]
    public async Task LoadAsync_ReturnsNullOnHttpError()
    {
        using var service = new RemoteImageService(new HttpClient(new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)))));

        var image = await service.LoadAsync("https://cdn.example.com/missing.png");

        Assert.Null(image);
    }

    [Fact]
    public async Task LoadAsync_ReturnsNullWhenContentLengthExceedsLimit()
    {
        using var service = new RemoteImageService(new HttpClient(new StubHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(MinimalPng)
            };
            response.Content.Headers.ContentLength = 9 * 1024 * 1024;
            return Task.FromResult(response);
        })));

        var image = await service.LoadAsync("https://cdn.example.com/huge.png");

        Assert.Null(image);
    }

    [Fact]
    public async Task LoadAsync_PropagatesCallerCancellationDuringDownload()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var service = new RemoteImageService(new HttpClient(new StubHandler(async (_, cancellationToken) =>
        {
            await gate.Task.WaitAsync(cancellationToken);
            return SuccessImage();
        })));

        using var cancellationSource = new CancellationTokenSource();
        var loadTask = service.LoadAsync("https://cdn.example.com/slow.png", cancellationToken: cancellationSource.Token);
        await Task.Delay(50);
        await cancellationSource.CancelAsync();
        gate.TrySetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await loadTask);
    }

    [Fact(Timeout = 30_000)]
    public async Task LoadAsync_ReturnsNullWhenHttpRequestTimesOut()
    {
        using var service = new RemoteImageService(new HttpClient(new StubHandler(async (_, cancellationToken) =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }

            return SuccessImage();
        })));

        var image = await service.LoadAsync("https://cdn.example.com/timeout.png");

        Assert.Null(image);
    }

    [Fact]
    public async Task LoadAsync_ReturnsNullWhenLocalFileMissingAndUrlInvalid()
    {
        Directory.CreateDirectory(_tempDirectory);
        var missingLocalPath = Path.Combine(_tempDirectory, "missing.png");
        using var service = new RemoteImageService(new HttpClient(new StubHandler((_, _) =>
            throw new InvalidOperationException("HTTP should not be used."))));

        var image = await service.LoadAsync("not-a-url", missingLocalPath);

        Assert.Null(image);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static HttpResponseMessage SuccessImage()
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(MinimalPng)
            {
                Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png") }
            }
        };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return send(request, cancellationToken);
        }
    }
}
