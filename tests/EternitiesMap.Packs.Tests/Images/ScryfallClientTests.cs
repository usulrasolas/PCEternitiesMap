using System.Net;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests.Images;

public class ScryfallClientTests
{
    private const string Id = "0b3f8a52-2d60-4d4e-9a53-2b6f0f4d7a11";
    private const string ApiUrl = "https://api.scryfall.com/cards/" + Id;
    private const string ImgUrl = "https://cards.scryfall.io/large/front/d/6/" + Id + ".jpg?1783936929";
    private static readonly byte[] Jpeg = TestImages.Jpeg();

    private static string CardJson(string url) => $$$"""{"object":"card","id":"{{{Id}}}","name":"X","image_uris":{"large":"{{{url}}}","small":"{{{url}}}"}}""";

    private static (ScryfallClient client, FakeHttpHandler handler, FakeTimeProvider time) Make()
    {
        var time = new FakeTimeProvider();
        var handler = new FakeHttpHandler(time);
        return (new ScryfallClient(handler, new RequestGate(TimeSpan.FromMilliseconds(100), time), time), handler, time);
    }

    /// <summary>
    /// Runs the task while advancing the fake clock so gate delays elapse without real sleeping.
    /// Bounded by an overall wall-clock deadline instead of a fixed iteration count, so a broken test fails fast.
    /// </summary>
    internal static async Task<T> Pump<T>(Task<T> task, FakeTimeProvider time)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (!task.IsCompleted)
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Timed out after 15 s while pumping the fake clock.");
            // Coarse fake-clock steps keep the number of real yields small (Windows timer resolution is ~15 ms);
            // the real delay lets timer continuations and caller awaits record their fake-clock times first.
            time.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Delay(1, CancellationToken.None);
        }
        return await task;
    }

    private static Task<FetchResult> Fetch(ScryfallClient c, string id, FakeTimeProvider t) => Pump(c.FetchImageAsync(id, CancellationToken.None), t);

    [Fact]
    public void Constructor_RedirectEnabledSocketsHttpHandler_Throws()
    {
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = true };
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), TimeProvider.System);
        var ex = Assert.Throws<ArgumentException>(() => new ScryfallClient(handler, gate));
        Assert.Equal("handler", ex.ParamName);
        Assert.StartsWith("ScryfallClient needs a handler with redirects disabled.", ex.Message);
    }

    [Fact]
    public void Constructor_RedirectEnabledHttpClientHandler_Throws()
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = true };
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), TimeProvider.System);
        var ex = Assert.Throws<ArgumentException>(() => new ScryfallClient(handler, gate));
        Assert.Equal("handler", ex.ParamName);
        Assert.StartsWith("ScryfallClient needs a handler with redirects disabled.", ex.Message);
    }

    [Fact]
    public void Constructor_RedirectEnabledSocketsHandlerInsideWrappers_Throws()
    {
        using var handler = new WrapperHandler(new WrapperHandler(new SocketsHttpHandler { AllowAutoRedirect = true }));
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), TimeProvider.System);
        var ex = Assert.Throws<ArgumentException>(() => new ScryfallClient(handler, gate));
        Assert.Equal("handler", ex.ParamName);
    }

    [Fact]
    public void Constructor_RedirectEnabledHttpClientHandlerInsideWrapper_Throws()
    {
        using var handler = new WrapperHandler(new HttpClientHandler { AllowAutoRedirect = true });
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), TimeProvider.System);
        var ex = Assert.Throws<ArgumentException>(() => new ScryfallClient(handler, gate));
        Assert.Equal("handler", ex.ParamName);
    }

    private sealed class WrapperHandler : DelegatingHandler
    {
        public WrapperHandler(HttpMessageHandler inner) : base(inner) { }
    }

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
    [InlineData("https://cards.scryfall.io:8443/a.jpg")]
    [InlineData("https://user:pw@cards.scryfall.io/a.jpg")]
    [InlineData("https://user@cards.scryfall.io/a.jpg")]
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
    public async Task Client_ValidPngImage_Accepted()
    {
        var (c, h, t) = Make();
        var png = TestImages.Png(240, 336);
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, png, "image/png");
        var r = await Fetch(c, Id, t);
        Assert.Null(r.Error);
        Assert.Equal(png, r.Bytes);
    }

    [Theory]
    [InlineData("jpeg-header-only")]
    [InlineData("png-header-only")]
    [InlineData("jpeg-missing-eoi")]
    [InlineData("jpeg-no-dimensions")]
    [InlineData("png-no-dimensions")]
    public async Task Client_HeaderOnlyOrMalformedImage_Refused(string kind)
    {
        var (c, h, t) = Make();
        var bytes = kind switch
        {
            "jpeg-header-only" => TestImages.JpegHeaderOnly(100, 100),
            "png-header-only" => TestImages.PngHeaderOnly(100, 100),
            "jpeg-missing-eoi" => TestImages.Jpeg()[..^2],
            "jpeg-no-dimensions" => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 1, 2, 3, 4, 0xFF, 0xD9],
            _ => TestImages.PngHeaderOnly(0, 0),
        };
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, bytes, "image/jpeg");
        var r = await Fetch(c, Id, t);
        Assert.Equal("not an image", r.Error);
        Assert.Null(r.Bytes);
    }

    [Theory]
    [InlineData("jpeg-oversize-dimension")]
    [InlineData("jpeg-oversize-pixels")]
    [InlineData("png-oversize-dimension")]
    [InlineData("png-oversize-pixels")]
    public async Task Client_DecompressionBombImage_Refused(string kind)
    {
        var (c, h, t) = Make();
        var bytes = kind switch
        {
            "jpeg-oversize-dimension" => TestImages.Jpeg(ImageBytes.MaxDimension + 1, 100),
            "jpeg-oversize-pixels" => TestImages.Jpeg(10000, 10000),
            "png-oversize-dimension" => TestImages.Png(100, ImageBytes.MaxDimension + 1),
            _ => TestImages.Png(10000, 10000),
        };
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, bytes, "image/jpeg");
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
    public async Task Client_429WithRetryAfter_BackoffUsesHeader()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.TooManyRequests, []);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(3));
            return r;
        });
        Assert.Equal("Scryfall asked us to slow down", (await Fetch(c, Id, t)).Error);

        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        Assert.True(h.Requests[1].At - h.Requests[0].At >= TimeSpan.FromSeconds(3),
            $"gap was {h.Requests[1].At - h.Requests[0].At}");
    }

    [Fact]
    public async Task Client_429WithRetryAfterDate_BackoffUsesDate()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.TooManyRequests, []);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(t.GetUtcNow().AddSeconds(2));
            return r;
        });
        Assert.Equal("Scryfall asked us to slow down", (await Fetch(c, Id, t)).Error);

        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        Assert.True(h.Requests[1].At - h.Requests[0].At >= TimeSpan.FromSeconds(2),
            $"gap was {h.Requests[1].At - h.Requests[0].At}");
    }

    [Fact]
    public async Task Client_429WithHugeRetryAfter_BackoffClampedToThirtySeconds()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.TooManyRequests, []);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromHours(1));
            return r;
        });
        Assert.Equal("Scryfall asked us to slow down", (await Fetch(c, Id, t)).Error);

        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        var gap = h.Requests[1].At - h.Requests[0].At;
        Assert.True(gap >= TimeSpan.FromSeconds(30) && gap < TimeSpan.FromSeconds(35), $"gap was {gap}");
    }

    [Fact]
    public async Task Client_503WithRetryAfter_BackoffUsesHeader_ErrorTextUnchanged()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.ServiceUnavailable, []);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(3));
            return r;
        });
        Assert.Equal("Scryfall returned 503", (await Fetch(c, Id, t)).Error);

        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        Assert.True(h.Requests[1].At - h.Requests[0].At >= TimeSpan.FromSeconds(3),
            $"gap was {h.Requests[1].At - h.Requests[0].At}");
    }

    [Fact]
    public async Task Client_503WithoutRetryAfter_BacksOffAtLeastOneSecond()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, HttpStatusCode.ServiceUnavailable, []);
        Assert.Equal("Scryfall returned 503", (await Fetch(c, Id, t)).Error);

        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        var gap = h.Requests[1].At - h.Requests[0].At;
        Assert.True(gap >= TimeSpan.FromSeconds(1) && gap < TimeSpan.FromSeconds(5), $"gap was {gap}");
    }

    [Fact]
    public async Task Client_503WithHugeRetryAfter_BackoffClampedToThirtySeconds()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.ServiceUnavailable, []);
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromHours(1));
            return r;
        });
        Assert.Equal("Scryfall returned 503", (await Fetch(c, Id, t)).Error);

        await Fetch(c, Id, t);
        Assert.Equal(2, h.Requests.Count);
        var gap = h.Requests[1].At - h.Requests[0].At;
        Assert.True(gap >= TimeSpan.FromSeconds(30) && gap < TimeSpan.FromSeconds(35), $"gap was {gap}");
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
    public async Task Gate_RunAsync_HoldsLeaseUntilActionCompletes()
    {
        var time = new FakeTimeProvider();
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), time);
        var starts = new List<DateTimeOffset>();
        async Task<int> Work(int id)
        {
            lock (starts) starts.Add(time.GetUtcNow());
            await Task.Delay(TimeSpan.FromMilliseconds(150), time);
            return id;
        }
        var all = Task.WhenAll(
            gate.RunAsync(ct => Work(1), CancellationToken.None),
            gate.RunAsync(ct => Work(2), CancellationToken.None));
        await Pump(all.ContinueWith(_ => 0), time);
        Assert.Equal(2, starts.Count);
        starts.Sort();
        Assert.True(starts[1] - starts[0] >= TimeSpan.FromMilliseconds(150), $"gap was {starts[1] - starts[0]}");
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
        Task<int> Call() => gate.RunAsync(_ =>
        {
            // Record while holding the gate: recording after WaitAsync returns let the pump advance the fake
            // clock before the continuation ran, making two callers observe the same timestamp.
            lock (starts) starts.Add(time.GetUtcNow());
            return Task.FromResult(0);
        }, CancellationToken.None);
        var all = Task.WhenAll(Call(), Call(), Call());
        await Pump(all.ContinueWith(_ => 0), time);
        Assert.Equal(3, starts.Count);
        starts.Sort();
        Assert.True(starts[1] - starts[0] >= TimeSpan.FromMilliseconds(100), $"gaps: {starts[1] - starts[0]}, {starts[2] - starts[1]}");
        Assert.True(starts[2] - starts[1] >= TimeSpan.FromMilliseconds(100), $"gaps: {starts[1] - starts[0]}, {starts[2] - starts[1]}");
    }

    [Fact]
    public async Task Gate_WallClockSetBack_DoesNotStallTheQueue()
    {
        var time = new FakeTimeProvider();
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), time);
        await gate.WaitAsync(CancellationToken.None);
        time.SkewWallClock(TimeSpan.FromHours(-1));
        var second = gate.WaitAsync(CancellationToken.None);
        Assert.False(second.IsCompleted);
        time.Advance(TimeSpan.FromMilliseconds(100));
        await second.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Gate_WallClockSetForward_DoesNotVoidAPause()
    {
        var time = new FakeTimeProvider();
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), time);
        gate.Pause(TimeSpan.FromSeconds(30));
        time.SkewWallClock(TimeSpan.FromHours(1));
        var waiter = gate.WaitAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(29));
        Assert.False(waiter.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));
        await waiter.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Client_Redirect_ApiRequest_IsError()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () => { var r = new HttpResponseMessage(HttpStatusCode.Found); r.Headers.Location = new Uri("https://evil.example.com/x"); return r; });
        Assert.Equal("Scryfall returned 302", (await Fetch(c, Id, t)).Error);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Client_Redirect_ImageRequest_IsForeignHost()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, () => { var r = new HttpResponseMessage(HttpStatusCode.Found); r.Headers.Location = new Uri("https://evil.example.com/x.jpg"); return r; });
        var r = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", r.Error);
        Assert.Null(r.Bytes);
    }

    [Fact]
    public async Task Client_FollowedRedirectToOtherHost_Refused()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.OK, Jpeg, "image/jpeg");
            r.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example.com/x.jpg");
            return r;
        });
        var res = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", res.Error);
        Assert.Null(res.Bytes);
    }

    [Theory]
    [InlineData("https://cards.scryfall.io:8443/large/x.jpg")]
    [InlineData("https://user@cards.scryfall.io/large/x.jpg")]
    [InlineData("https://user:pw@cards.scryfall.io/large/x.jpg")]
    public async Task Client_FollowedRedirectWithNonDefaultPortOrUserInfo_Refused(string finalUrl)
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.OK, Jpeg, "image/jpeg");
            r.RequestMessage = new HttpRequestMessage(HttpMethod.Get, finalUrl);
            return r;
        });
        var res = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", res.Error);
        Assert.Null(res.Bytes);
    }

    [Fact]
    public async Task Client_FollowedRedirectOnApi_Refused()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.OK, System.Text.Encoding.UTF8.GetBytes(CardJson(ImgUrl)), "application/json");
            r.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://api.scryfall.com/cards/x");
            return r;
        });
        Assert.Equal("unexpected image host", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_ApiResponseMissingRequestMessage_Refused()
    {
        var (c, h, t) = Make();
        h.OmitRequestMessageForUrl = ApiUrl;
        h.Json(ApiUrl, CardJson(ImgUrl));
        var r = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", r.Error);
        Assert.Null(r.Bytes);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Client_ImageResponseMissingRequestMessage_Refused()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, HttpStatusCode.OK, Jpeg, "image/jpeg");
        h.OmitRequestMessageForUrl = ImgUrl;
        var r = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", r.Error);
        Assert.Null(r.Bytes);
    }

    [Fact]
    public async Task Client_ApiResponseRequestUriMismatchSameHost_Refused()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.OK, System.Text.Encoding.UTF8.GetBytes(CardJson(ImgUrl)), "application/json");
            r.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://api.scryfall.com/cards/00000000-0000-4000-8000-000000000000");
            return r;
        });
        Assert.Equal("unexpected image host", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Client_ImageResponseRequestUriMismatchSameHost_Refused()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.OK, Jpeg, "image/jpeg");
            r.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://cards.scryfall.io/large/front/other.jpg");
            return r;
        });
        var res = await Fetch(c, Id, t);
        Assert.Equal("unexpected image host", res.Error);
        Assert.Null(res.Bytes);
    }

    [Fact]
    public async Task Client_StalledBody_TimesOutAsUnreachable()
    {
        var (c, h, t) = Make();
        h.Json(ApiUrl, CardJson(ImgUrl)).On(ImgUrl, () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) });
        var r = await Fetch(c, Id, t);
        Assert.Equal("Scryfall couldn't be reached", r.Error);
    }

    [Fact]
    public async Task Client_UnexpectedHandlerException_Unreachable()
    {
        var (c, h, t) = Make();
        h.On(ApiUrl, () => throw new InvalidOperationException("boom"));
        Assert.Equal("Scryfall couldn't be reached", (await Fetch(c, Id, t)).Error);
    }

    [Fact]
    public async Task Gate_PauseWhileWaiterDelayed_WaiterStartsAfterPause()
    {
        var time = new FakeTimeProvider();
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), time);
        await gate.WaitAsync(CancellationToken.None);
        var t0 = time.GetUtcNow();
        // The waiter registers its fake-clock delay synchronously before WaitAsync returns.
        var waiter = gate.WaitAsync(CancellationToken.None);
        gate.Pause(TimeSpan.FromSeconds(1));
        await Pump(waiter.ContinueWith(_ => 0), time);
        Assert.True(time.GetUtcNow() - t0 >= TimeSpan.FromMilliseconds(1100), $"started at +{time.GetUtcNow() - t0}");
    }

    [Fact]
    public async Task Gate_CancelledWaiter_DoesNotBreakLaterOnes()
    {
        var time = new FakeTimeProvider();
        var gate = new RequestGate(TimeSpan.FromMilliseconds(100), time);
        await gate.WaitAsync(CancellationToken.None);
        using var cts = new CancellationTokenSource();
        var cancelled = gate.WaitAsync(cts.Token);
        var later = gate.WaitAsync(CancellationToken.None);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.WaitAsync(TimeSpan.FromSeconds(5)));
        await Pump(later.ContinueWith(_ => 0), time);
        Assert.True(later.IsCompletedSuccessfully);
    }

    private sealed class StalledStream : Stream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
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
