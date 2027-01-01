using System.Collections.Concurrent;
using System.Net;
using Avalonia.Headless.XUnit;
using Mosaic.Contracts;
using Mosaic.Desktop.Services;
using Mosaic.TestKit;

namespace Mosaic.Desktop.Tests;

public class PictureCacheTests
{
    /// <summary>A server that notes each picture asked for and answers only when told to.</summary>
    private sealed class SlowServer(byte[] picture) : HttpMessageHandler
    {
        public ConcurrentQueue<string> Asked { get; } = new();
        public SemaphoreSlim Gate { get; } = new(0);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Enqueue(request.RequestUri!.PathAndQuery);
            await Gate.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(picture) };
        }
    }

    private static AssetDto Asset(int n) => new(n, n.ToString("x64"), 1, "photo", n + ".jpg", 10, 10, null, null);

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(25);
        Assert.True(condition(), "Waited 5 seconds for: " + what);
    }

    [AvaloniaFact]
    public async Task The_large_picture_does_not_wait_behind_thumbnails_and_the_newest_thumbnail_goes_first()
    {
        var server = new SlowServer(File.ReadAllBytes(Path.Combine(Fixtures.Archive, "faces/mona-lisa.jpg")));
        var client = new MosaicClient(new HttpClient(server) { BaseAddress = new Uri("http://test/") }, "a slow server", "boo");
        var cache = new PictureCache(client, Fixtures.NewTempFolder("picture-cache"));

        // A grid was scrolled through: twenty thumbnails asked for, one after the other. Six are fetched at once.
        var thumbs = Enumerable.Range(1, 20).Select(n => cache.GetAsync(Asset(n), ImageSize.Thumb)).ToList();
        await UntilAsync(() => server.Asked.Count == 6, "six thumbnails on their way");
        // The large picture is asked for now: it goes out at once, whatever waits.
        var large = cache.GetAsync(Asset(99), ImageSize.View);
        await UntilAsync(() => server.Asked.Count == 7, "the large picture on its way");
        Assert.Equal("/assets/99/image?size=view", server.Asked.Last());

        // One answer at a time: each place that gets free goes to the thumbnail asked for last.
        for (var i = 0; i < 3; i++)
        {
            var before = server.Asked.Count;
            server.Gate.Release();
            await UntilAsync(() => server.Asked.Count == before + 1, "the next thumbnail");
        }
        Assert.Equal(["/assets/20/image?size=thumb", "/assets/19/image?size=thumb", "/assets/18/image?size=thumb"], server.Asked.Skip(7));

        server.Gate.Release(100);
        Assert.NotNull(await large);
        Assert.All(await Task.WhenAll(thumbs), Assert.NotNull);
        // Asked again, a picture comes from disk: the server is not asked.
        var asked = server.Asked.Count;
        Assert.NotNull(await cache.GetAsync(Asset(3), ImageSize.Thumb));
        Assert.Equal(asked, server.Asked.Count);
    }
}
