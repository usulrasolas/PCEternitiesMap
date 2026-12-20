using System.Net;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests.Images;

public class ScryfallClientTests
{
    private const string Id = "0b3f8a52-2d60-4d4e-9a53-2b6f0f4d7a11";
    private const string ApiUrl = "https://api.scryfall.com/cards/" + Id;
    private const string ImgUrl = "https://cards.scryfall.io/large/front/d/6/" + Id + ".jpg?1783936929";
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private static string CardJson(string url) => $$$"""{"object":"card","id":"{{{Id}}}","name":"X","image_uris":{"large":"{{{url}}}","small":"{{{url}}}"}}""";

    private static (ScryfallClient client, FakeHttpHandler handler, FakeTimeProvider time) Make()
    {
        var time = new FakeTimeProvider();
        var handler = new FakeHttpHandler(time);
        return (new ScryfallClient(handler, new RequestGate(TimeSpan.FromMilliseconds(100), time)), handler, time);
    }

    /// <summary>Runs the task while advancing the fake clock so gate delays elapse without real sleeping.</summary>
    internal static async Task<T> Pump<T>(Task<T> task, FakeTimeProvider time)
    {
        for (var i = 0; i < 2000 && !task.IsCompleted; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(50));
            await Task.Delay(1);
        }
        return await task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private static Task<FetchResult> Fetch(ScryfallClient c, string id, FakeTimeProvider t) => Pump(c.FetchImageAsync(id, CancellationToken.None), t);

    [Fact]
    public async Task Client_ValidCard_ReturnsJpegBytes()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, Jpeg, "image/jpeg");
        var r = await Fetch(c, Id, t);
        Assert.Null(r.Error);
        Assert.Equal(Jpeg, r.Bytes);
    }

    [Fact]
    public async Task Client_UsesCardFacesWhenNoImageUris()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, $$$"""{"object":"card","card_faces":[{"image_uris":{"large":"{{{ImgUrl}}}"}},{"name":"b"}]}""")
         .On(ImgUrl, HttpStatusCode.OK, Jpeg);
        var r = await Fetch(c, Id, t);
        Assert.Equal(Jpeg, r.Bytes);
    }

    [Fact]
    public async Task Client_SendsUserAgentAndAccept()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, Jpeg);
        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        Assert.All(h.Requests, r => Assert.Equal("EternitiesMap/2.0", r.UserAgent));
        Assert.Equal("application/json", h.Requests[0].Accept);
        Assert.Equal("image/*", h.Requests[1].Accept);
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("not-a-guid")]
    [InlineData("")]
    public async Task Client_NonGuidId_Refused(string id)
    {
        var (c, h, t) = Make();
        var r = await Fetch(c, id, t);
        Assert.Equal("invalid Scryfall id", r.Error);
        Assert.Null(r.Bytes);
        Assert.Empty(h.Requests);
    }

    [Theory]
    [InlineData("https://evil.example.com/a.jpg")]
    [InlineData("http://cards.scryfall.io/a.jpg")]
    [InlineData("https://cards.scryfall.io.evil.com/a.jpg")]
    [InlineData("not a url")]
    public async Task Client_ForeignImageHost_Refused(string url)
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(url));
        var r = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", r.Error);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Client_NoImageUrl_Error()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, """{"object":"card","name":"x"}""");
        Assert.Equal("no image available", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_HtmlInsteadOfImage_Refused()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, "<html>oops</html>"u8.ToArray(), "text/html");
        var r = await Fetch(c, Id, t);
        Assert.Equal("not an image", r.Error);
        Assert.Null(r.Bytes);
    }

    [Fact]
    public async Task Client_Oversize_Refused_ByContentLength()
    {
        var (c, h, t) = Make();
        var big = new byte[5 * 1024 * 1024 + 1];
        big[0] = 0xFF; big[1] = 0xD8; big[2] = 0xFF;
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, big);
        Assert.Equal("image too large", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_Oversize_Refused_WhenStreamedWithoutLength()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, () =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new EndlessStream()) };
            return r;
        });
        Assert.Equal("image too large", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_404_Error()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, HttpStatusCode.NotFound, []);
        Assert.Equal("Scryfall returned 404", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_ImageServer500_Error()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.InternalServerError, []);
        Assert.Equal("Scryfall returned 500", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_429_BackoffApplied()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, HttpStatusCode.TooManyRequests, []);
        var r = await Fetch(c, Id, t);
        Assert.Equal("Scryfall asked us to slow down", r.Error);

        var second = await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        Assert.True(h.Requests[1].At - h.Requests[0].At >= TimeSpan.FromMilliseconds(1100),
            $"gap was {h.Requests[1].At - h.Requests[0].At}");
    }

    [Fact]
    public async Task Client_NetworkException_Unreachable()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () => throw new HttpRequestException("dns"));
        var r = await Fetch(c, Id, t);
        Assert.Equal("Scryfall couldn't be reached", r.Error);
    }

    [Fact]
    public async Task Client_Cancelled_Throws()
    {
        var (c, _, _) = Make();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => c.FetchImageAsync(Id, cts.Token));
    }

    [Fact]
    public async Task Gate_EnforcesMinInterval()
    {
        var time = new FakeTimeProvider();
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), time);
        var starts = new List<DateTimeOffset>();
        async Task<int> Call() { await gate.WaitAsync(CancellationToken.None); lock (starts) starts.Add(time.GetUtcNow()); return 0; }
        var all = Task.WhenAll(Call(), Call(), Call());
        await Pump(all.ContinueWith(_ => 0), time);
        Assert.Equal(3, starts.Count);
        starts.Sort();
        Assert.True(starts[1] - starts[0] >= TimeSpan.FromMilliseconds(100));
        Assert.True(starts[2] - starts[1] >= TimeSpan.FromMilliseconds(100));
    }

    private sealed class EndlessStream : Stream
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            Array.Clear(buffer, offset, count);
            if (offset == 0 && !_first) { _first = true; buffer[0] = 0xFF; buffer[1] = 0xD8; buffer[2] = 0xFF; }
            return count;
        }
        private bool _first;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }
}
