using System.Net;
using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests.Images;

public sealed class ScryfallDownloaderTests : IDisposable
{
    private static readonly byte[] Jpeg = TestImages.Jpeg();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-dl-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new();
    private readonly FakeHttpHandler _handler;
    private readonly ScryfallDiskCache _cache;
    private readonly ScryfallDownloader _dl;

    public ScryfallDownloaderTests()
    {
        _handler = new FakeHttpHandler(_time);
        _cache = new ScryfallDiskCache(_dir);
        var client = new ScryfallClient(_handler, new RequestGate(TimeSpan.FromMilliseconds(100), _time), _time);
        _dl = new ScryfallDownloader(client, _cache, _time);
    }

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private sealed class SyncProgress : IProgress<DownloadProgress>
    {
        public List<DownloadProgress> Items { get; } = [];
        public void Report(DownloadProgress value) => Items.Add(value);
    }

    private static string NewId() => Guid.NewGuid().ToString("D");
    private static string Api(string id) => "https://api.scryfall.com/cards/" + id;
    private static string Img(string id) => "https://cards.scryfall.io/large/front/" + id + ".jpg";
    private static CardDef Card(string? id) => new("t:" + (id ?? "none"), "N", CardKind.Plane, null, [], null, id);

    private void Serve(string id) =>
        _handler.Json(Api(id), $$$"""{"image_uris":{"large":"{{{Img(id)}}}"}}""").On(Img(id), HttpStatusCode.OK, Jpeg, "image/jpeg");

    private void Offline(string id) =>
        _handler.On(Api(id), () => throw new HttpRequestException("no network"));

    private Task<DownloadSummary> Run(IEnumerable<CardDef> cards, IProgress<DownloadProgress>? p = null, CancellationToken ct = default)
        => ScryfallClientTests.Pump(_dl.DownloadMissingAsync(cards, p, ct), _time);

    [Fact]
    public async Task Download_CorruptCachedFile_RefetchedAndOverwritten()
    {
        var id = NewId();
        Serve(id);
        var path = Path.Combine(_dir, Guid.Parse(id).ToString("D") + ".jpg");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "<html>not an image</html>");
        Assert.Null(_cache.PathFor(id));

        var s = await Run([Card(id)]);

        Assert.Equal(new DownloadSummary(1, 0, 0, false, null), s);
        Assert.Equal(2, _handler.Requests.Count);
        Assert.Equal(path, _cache.PathFor(id));
        Assert.Equal(Jpeg, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Download_HeaderOnlyCachedFile_RefetchedAndOverwritten()
    {
        var id = NewId();
        Serve(id);
        var path = Path.Combine(_dir, Guid.Parse(id).ToString("D") + ".jpg");
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(path, TestImages.JpegHeaderOnly(100, 100));
        Assert.Null(_cache.PathFor(id));

        var s = await Run([Card(id)]);

        Assert.Equal(new DownloadSummary(1, 0, 0, false, null), s);
        Assert.Equal(path, _cache.PathFor(id));
        Assert.Equal(Jpeg, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Download_TooManyUniqueIds_RefusedWithoutWork()
    {
        Assert.True(ScryfallDownloader.MaxUniqueIdsPerRun >= 100);
        var cards = Enumerable.Range(0, ScryfallDownloader.MaxUniqueIdsPerRun + 1).Select(_ => Card(NewId())).ToList();
        var p = new SyncProgress();

        var s = await Run(cards, p);

        Assert.False(s.Cancelled);
        Assert.Equal(0, s.Downloaded);
        Assert.Equal(0, s.AlreadyCached);
        Assert.Equal(cards.Count, s.Failed);
        Assert.Equal("Too many images to download at once — using bundled images", s.Message);
        Assert.Empty(_handler.Requests);
        Assert.Equal(cards.Count, p.Items[^1].Done);
        Assert.Equal(cards.Count, p.Items[^1].Total);
    }

    [Fact]
    public async Task Download_FetchesOnlyMissing_RaisesImageStored()
    {
        string cached = NewId(), missing = NewId();
        _cache.Store(cached, Jpeg);
        Serve(missing);
        var stored = new List<string>();
        _dl.ImageStored += stored.Add;

        var s = await Run([Card(cached), Card(missing), Card(null), Card("not-a-guid")]);

        Assert.Equal(new DownloadSummary(1, 1, 0, false, null), s);
        Assert.Equal([missing], stored);
        Assert.NotNull(_cache.PathFor(missing));
        Assert.DoesNotContain(_handler.Requests, r => r.Uri.ToString().Contains(cached));
    }

    [Fact]
    public async Task Download_ReportsProgress()
    {
        string a = NewId(), b = NewId(), c = NewId();
        Serve(a); Serve(b); _handler.On(Api(c), HttpStatusCode.NotFound, []);
        var p = new SyncProgress();

        var s = await Run([Card(a), Card(b), Card(c)], p);

        Assert.Equal(2, s.Downloaded);
        Assert.Equal(1, s.Failed);
        Assert.Equal([0, 1, 2, 3], p.Items.Select(i => i.Done).ToArray());
        Assert.All(p.Items, i => Assert.Equal(3, i.Total));
        Assert.Equal(1, p.Items[^1].Failed);
        Assert.NotNull(p.Items[^1].LastError);
    }

    [Fact]
    public async Task Download_Offline_AllFail_NoThrow()
    {
        var ids = Enumerable.Range(0, 8).Select(_ => NewId()).ToArray();
        foreach (var id in ids) Offline(id);
        var p = new SyncProgress();

        var s = await Run(ids.Select(Card), p);

        Assert.Equal(0, s.Downloaded);
        Assert.Equal(8, s.Failed);
        Assert.False(s.Cancelled);
        Assert.Equal("Scryfall couldn't be reached — using bundled images", s.Message);
        Assert.Equal(5, _handler.Requests.Count);
        Assert.Equal(8, p.Items[^1].Done);
    }

    [Fact]
    public async Task Download_UnreachableStreakResetsOnSuccess()
    {
        var ids = Enumerable.Range(0, 9).Select(_ => NewId()).ToArray();
        for (var i = 0; i < ids.Length; i++)
            if (i == 4) Serve(ids[i]); else Offline(ids[i]);

        var s = await Run(ids.Select(Card));

        // 4 failures, success, then 4 more failures: never 5 in a row.
        Assert.Null(s.Message);
        Assert.Equal(1, s.Downloaded);
        Assert.Equal(8, s.Failed);
        Assert.Equal(9, _handler.Requests.Count(r => r.Uri.Host == "api.scryfall.com"));
    }

    // A server that answers 5xx to everything is as unreachable as one that doesn't answer.
    [Fact]
    public async Task Download_ServerErrors_CountAsUnreachable_AndAreRetriedInALaterRun()
    {
        var ids = Enumerable.Range(0, 7).Select(_ => NewId()).ToArray();
        foreach (var id in ids) _handler.On(Api(id), HttpStatusCode.InternalServerError, []);

        var s = await Run(ids.Select(Card));

        Assert.Equal("Scryfall couldn't be reached — using bundled images", s.Message);
        Assert.Equal(7, s.Failed);
        Assert.Equal(5, _handler.Requests.Count);

        // Not remembered as refused: once the server recovers, the same ids download.
        foreach (var id in ids) Serve(id);
        var later = await Run(ids.Select(Card));
        Assert.Equal(7, later.Downloaded);
    }

    private void RateLimit(string id, TimeSpan? retryAfter = null) =>
        _handler.On(Api(id), () =>
        {
            var r = FakeHttpHandler.Bytes(HttpStatusCode.TooManyRequests, []);
            if (retryAfter is { } delay) r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(delay);
            return r;
        });

    // A 429 means "stop asking": the run ends at once instead of trying the next id.
    [Fact]
    public async Task Download_429_StopsTheRunAtOnce()
    {
        string a = NewId(), b = NewId();
        RateLimit(a);
        Serve(b);

        var s = await Run([Card(a), Card(b)]);

        Assert.Equal(0, s.Downloaded);
        Assert.Equal(2, s.Failed);
        Assert.Equal("Scryfall asked us to slow down — using bundled images", s.Message);
        Assert.Single(_handler.Requests);
    }

    // The hold-off outlives the run: a new game started inside Retry-After sends nothing at all.
    [Fact]
    public async Task Download_AfterA429_LaterRunsSendNothingUntilRetryAfterHasPassed()
    {
        string a = NewId(), b = NewId();
        RateLimit(a, TimeSpan.FromMinutes(10));
        Serve(b);
        await Run([Card(a), Card(b)]);
        Assert.Single(_handler.Requests);

        _time.Advance(TimeSpan.FromMinutes(9));
        var held = await Run([Card(b)]);
        Assert.Equal("Scryfall asked us to slow down — using bundled images", held.Message);
        Assert.Equal(1, held.Failed);
        Assert.Single(_handler.Requests); // still nothing sent

        _time.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        var after = await Run([Card(b)]);
        Assert.Equal(new DownloadSummary(1, 0, 0, false, null), after);
    }

    [Fact]
    public async Task Download_429WithHugeRetryAfter_HoldIsCappedAtFifteenMinutes()
    {
        string a = NewId(), b = NewId();
        RateLimit(a, TimeSpan.FromHours(6));
        Serve(b);
        await Run([Card(a)]);

        _time.Advance(ScryfallClient.MaxRateLimitHold + TimeSpan.FromSeconds(1));
        var after = await Run([Card(b)]);
        Assert.Equal(new DownloadSummary(1, 0, 0, false, null), after);
    }

    [Fact]
    public async Task Download_429_ReportsEveryRemainingIdAsFailed()
    {
        var ids = Enumerable.Range(0, 8).Select(_ => NewId()).ToArray();
        foreach (var id in ids) RateLimit(id);
        var p = new SyncProgress();

        var s = await Run(ids.Select(Card), p);

        Assert.Equal(0, s.Downloaded);
        Assert.Equal(0, s.AlreadyCached);
        Assert.Equal(8, s.Failed);
        Assert.False(s.Cancelled);
        Assert.Equal("Scryfall asked us to slow down — using bundled images", s.Message);
        Assert.Single(_handler.Requests);
        Assert.Equal(8, p.Items[^1].Done);
        Assert.Equal(8, p.Items[^1].Failed);
    }

    // Ids Scryfall refused for good are remembered for the rest of the process: a later run does not ask again.
    [Fact]
    public async Task Download_RefusedIds_AreNotRequestedAgainInLaterRuns()
    {
        string missing = NewId(), ok = NewId();
        _handler.On(Api(missing), HttpStatusCode.NotFound, []);
        Serve(ok);

        var first = await Run([Card(missing), Card(ok)]);
        Assert.Equal(1, first.Downloaded);
        Assert.Equal(1, first.Failed);
        var requests = _handler.Requests.Count;

        var second = await Run([Card(missing), Card(ok)]);
        Assert.Equal(new DownloadSummary(0, 1, 1, false, null), second);
        Assert.Equal(requests, _handler.Requests.Count);
    }

    [Fact]
    public async Task Download_ManyRefusedIdsInARow_StopsTheRun()
    {
        var ids = Enumerable.Range(0, 30).Select(_ => NewId()).ToArray();
        foreach (var id in ids) _handler.On(Api(id), HttpStatusCode.NotFound, []);

        var s = await Run(ids.Select(Card));

        Assert.Equal("Scryfall refused these images — using bundled images", s.Message);
        Assert.Equal(30, s.Failed);
        Assert.Equal(20, _handler.Requests.Count);
    }

    [Fact]
    public async Task Download_Cancel_StopsAndKeepsCompleted()
    {
        string a = NewId(), b = NewId(), c = NewId();
        Serve(a); Serve(b); Serve(c);
        using var cts = new CancellationTokenSource();
        _dl.ImageStored += _ => cts.Cancel();

        var s = await Run([Card(a), Card(b), Card(c)], ct: cts.Token);

        Assert.True(s.Cancelled);
        Assert.Equal(1, s.Downloaded);
        Assert.NotNull(_cache.PathFor(a));
        Assert.Null(_cache.PathFor(b));
        Assert.Null(_cache.PathFor(c));
    }

    [Fact]
    public async Task Download_AlreadyCancelled_ReturnsCancelled()
    {
        var a = NewId();
        Serve(a);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var s = await Run([Card(a)], ct: cts.Token);
        Assert.True(s.Cancelled);
        Assert.Equal(0, s.Downloaded);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task Download_EmptyAndAlreadyCancelled_ReturnsCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var s = await _dl.DownloadMissingAsync([], null, cts.Token);
        Assert.True(s.Cancelled);
        Assert.Equal(0, s.Downloaded + s.AlreadyCached + s.Failed);
    }

    private sealed class ThrowingProgress : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => throw new InvalidOperationException("progress boom");
    }

    [Fact]
    public async Task Download_ProgressThrows_StillFinishes()
    {
        string a = NewId();
        Serve(a);
        var s = await Run([Card(a)], new ThrowingProgress());
        Assert.Equal(1, s.Downloaded);
        Assert.False(s.Cancelled);
        Assert.NotNull(_cache.PathFor(a));
    }

    [Fact]
    public async Task Download_DuplicateIds_FetchedOnce()
    {
        var a = NewId();
        Serve(a);
        var s = await Run([Card(a), Card(a.ToUpperInvariant()), Card(a)]);
        Assert.Equal(1, s.Downloaded);
        Assert.Equal(2, _handler.Requests.Count); // api + image, once
    }

    // A save that fails (disk full, cache folder unwritable) would fail for every image: stop instead of
    // downloading the rest only to discard it.
    [Fact]
    public async Task Download_StoreFails_StopsTheRun()
    {
        string a = NewId(), b = NewId();
        var failing = new ScryfallDiskCache(_dir, (temp, bytes) => throw new IOException("disk full"));
        var client = new ScryfallClient(_handler, new RequestGate(TimeSpan.FromMilliseconds(100), _time), _time);
        var dl = new ScryfallDownloader(client, failing, _time);
        Serve(a); Serve(b);
        var p = new SyncProgress();

        var s = await ScryfallClientTests.Pump(dl.DownloadMissingAsync([Card(a), Card(b)], p, CancellationToken.None), _time);

        Assert.Equal(0, s.Downloaded);
        Assert.Equal(2, s.Failed);
        Assert.Equal("Downloaded images couldn't be saved — using bundled images", s.Message);
        Assert.Contains("couldn't save image", p.Items.Select(i => i.LastError));
        Assert.Equal(2, _handler.Requests.Count); // a's metadata and image; b was never requested
    }
    [Fact]
    public async Task Download_EarlyStop_CountsCachedRemainderAsAlreadyCached()
    {
        var offline = Enumerable.Range(0, 5).Select(_ => NewId()).ToArray();
        foreach (var id in offline) Offline(id);
        string cachedAfter = NewId(), missingAfter = NewId();
        _cache.Store(cachedAfter, Jpeg);
        var p = new SyncProgress();

        var s = await Run([.. offline.Select(Card), Card(cachedAfter), Card(missingAfter)], p);

        Assert.Equal("Scryfall couldn't be reached — using bundled images", s.Message);
        Assert.Equal(new DownloadSummary(0, 1, 6, false, s.Message), s);
        Assert.Equal(7, s.Downloaded + s.AlreadyCached + s.Failed);
        Assert.Equal(7, p.Items[^1].Done);
        Assert.Equal(6, p.Items[^1].Failed);
    }

    [Fact]
    public async Task Download_CancelMidFetch_ReturnsCancelled_NoThrow()
    {
        string a = NewId(), b = NewId();
        using var cts = new CancellationTokenSource();
        _handler.On(Api(a), () =>
        {
            cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("unreachable");
        });
        Serve(b);

        var s = await Run([Card(a), Card(b)], ct: cts.Token);

        Assert.True(s.Cancelled);
        Assert.Equal(0, s.Downloaded);
        Assert.Null(_cache.PathFor(b));
        Assert.DoesNotContain(_handler.Requests, r => r.Uri.ToString().Contains(b));
    }
    [Fact]
    public async Task Download_TwoConcurrentRuns_FetchEachIdOnce()
    {
        var ids = Enumerable.Range(0, 6).Select(_ => NewId()).ToArray();
        foreach (var id in ids) Serve(id);
        var stored = 0;
        _dl.ImageStored += _ => Interlocked.Increment(ref stored);
        var cards = ids.Select(Card).ToList();

        var both = Task.WhenAll(_dl.DownloadMissingAsync(cards, null, CancellationToken.None),
            _dl.DownloadMissingAsync(cards, null, CancellationToken.None));
        var r = await ScryfallClientTests.Pump(both, _time);

        Assert.Equal(6, _handler.Requests.Count(q => q.Uri.Host == "api.scryfall.com"));
        Assert.Equal(6, _handler.Requests.Count(q => q.Uri.Host == "cards.scryfall.io"));
        Assert.Equal(6, stored);
        Assert.All(r, s =>
        {
            Assert.Equal(0, s.Failed);
            Assert.False(s.Cancelled);
            Assert.Equal(6, s.Downloaded + s.AlreadyCached);
        });
    }

    [Fact]
    public async Task Download_CancelAfterLastImageStored_ReturnsCancelled()
    {
        var id = NewId();
        Serve(id);
        using var cts = new CancellationTokenSource();
        _dl.ImageStored += _ => cts.Cancel();

        var s = await Run([Card(id)], ct: cts.Token);

        Assert.True(s.Cancelled);
        Assert.Equal(1, s.Downloaded);
        Assert.NotNull(_cache.PathFor(id));
    }

    [Fact]
    public async Task Download_CancelledWhileWaitingForAnotherRun_ReturnsCancelled()
    {
        var ids = Enumerable.Range(0, 3).Select(_ => NewId()).ToArray();
        foreach (var id in ids) Serve(id);
        var cards = ids.Select(Card).ToList();
        using var cts = new CancellationTokenSource();

        var first = _dl.DownloadMissingAsync(cards, null, CancellationToken.None);
        var second = _dl.DownloadMissingAsync(cards, null, cts.Token);
        cts.Cancel();
        var s2 = await ScryfallClientTests.Pump(second, _time);
        var s1 = await ScryfallClientTests.Pump(first, _time);

        Assert.True(s2.Cancelled);
        Assert.Equal(0, s2.Downloaded);
        Assert.Equal(new DownloadSummary(3, 0, 0, false, null), s1);
    }
}
