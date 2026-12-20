using System.Net;
using System.Text.Json;
using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests.Images;

/// <summary>Opt-in: talks to the real Scryfall. Excluded from CI with <c>--filter "Category!=Network"</c>.</summary>
public sealed class ScryfallLiveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-live-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    [Trait("Category", "Network")]
    public async Task Live_DownloadsOneKnownCard()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoPaths.BuiltInPacks, "pca", "pack.json")));
        var id = doc.RootElement.GetProperty("cards").EnumerateArray()
            .Select(c => c.TryGetProperty("scryfallId", out var s) ? s.GetString() : null)
            .First(s => !string.IsNullOrEmpty(s))!;

        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
        var client = new ScryfallClient(handler, new RequestGate(TimeSpan.FromMilliseconds(100), TimeProvider.System), TimeProvider.System);
        var cache = new ScryfallDiskCache(_dir);
        var dl = new ScryfallDownloader(client, cache);

        var summary = await dl.DownloadMissingAsync([new CardDef("pca:live", "Live", CardKind.Plane, null, [], null, id)], null, CancellationToken.None);

        Assert.Equal(1, summary.Downloaded);
        var path = cache.PathFor(id);
        Assert.NotNull(path);
        Assert.True(new FileInfo(path!).Length > 1000);
    }
}
