using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Loading;

namespace EternitiesMap.Packs.Tests.Images;

public sealed class ImageResolverTests : IDisposable
{
    private const string Sid = "d6dc655e-d8ef-443a-bb3e-46c7ca1555ba";
    private static readonly byte[] Jpeg = TestImages.Jpeg();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "emap-res-" + Guid.NewGuid().ToString("N"));
    private readonly ScryfallDiskCache _cache;
    private readonly ImageResolver _resolver;
    private readonly PackCatalog _catalog;

    public ImageResolverTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "p1", "img"));
        File.WriteAllText(Path.Combine(_root, "p1", "img", "a.jpg"), "x");
        File.WriteAllText(Path.Combine(_root, "p1", "pack.json"), """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "cards": [ { "id": "a", "name": "A", "kind": "plane", "image": "img/a.jpg" } ] }
            """);
        _catalog = PackCatalog.Load(new FolderPackSource(_root, "built-in"), new TestSupport.InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
        _cache = new ScryfallDiskCache(Path.Combine(_root, "cache"));
        _resolver = new ImageResolver(new LocalImageResolver(_catalog), _cache);
    }

    public void Dispose() => Directory.Delete(_root, true);

    private static CardDef Card(string? image, string? scryfallId) =>
        new("p1:a", "A", CardKind.Plane, null, [], image, scryfallId);

    private string LocalPath => Path.GetFullPath(Path.Combine(_root, "p1", "img", "a.jpg"));

    [Fact]
    public void Off_UsesLocal()
    {
        var r = _resolver.Resolve(Card("img/a.jpg", Sid), useScryfall: false);
        Assert.Equal(new ResolvedImage(LocalPath, false, false), r);
    }

    [Fact]
    public void Off_NeverWantsDownload()
    {
        var r = _resolver.Resolve(Card(null, Sid), useScryfall: false);
        Assert.Equal(new ResolvedImage(null, false, false), r);
    }

    [Fact]
    public void On_CachedWins()
    {
        var cached = _cache.Store(Sid, Jpeg);
        var r = _resolver.Resolve(Card("img/a.jpg", Sid), useScryfall: true);
        Assert.Equal(new ResolvedImage(cached, true, false), r);
    }

    [Fact]
    public void On_NotCached_FallsBackToLocal_WantsDownload()
    {
        var r = _resolver.Resolve(Card("img/a.jpg", Sid), useScryfall: true);
        Assert.Equal(new ResolvedImage(LocalPath, false, true), r);
    }

    [Fact]
    public void On_CorruptCachedFile_FallsBackToLocal_WantsDownload()
    {
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        var cached = Path.Combine(_root, "cache", Guid.Parse(Sid).ToString("D") + ".jpg");
        File.WriteAllBytes(cached, TestImages.JpegHeaderOnly(100, 100));
        var r = _resolver.Resolve(Card("img/a.jpg", Sid), useScryfall: true);
        Assert.Equal(new ResolvedImage(LocalPath, false, true), r);
    }

    [Fact]
    public void On_NoScryfallId_LocalOnly()
    {
        Assert.Equal(new ResolvedImage(LocalPath, false, false), _resolver.Resolve(Card("img/a.jpg", null), true));
        Assert.Equal(new ResolvedImage(LocalPath, false, false), _resolver.Resolve(Card("img/a.jpg", "../../etc/passwd"), true));
    }

    [Fact]
    public void On_NothingAvailable_NullPath()
    {
        Assert.Equal(new ResolvedImage(null, false, true), _resolver.Resolve(Card(null, Sid), true));
        Assert.Equal(new ResolvedImage(null, false, false), _resolver.Resolve(Card(null, null), true));
    }
}
