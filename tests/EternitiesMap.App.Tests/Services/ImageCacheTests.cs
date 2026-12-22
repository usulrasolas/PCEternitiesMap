using Avalonia.Headless.XUnit;
using EternitiesMap.App.Services;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs;
using EternitiesMap.Packs.Images;
using EternitiesMap.Packs.Loading;

namespace EternitiesMap.App.Tests.Services;

public sealed class ImageCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "emap-imc-" + Guid.NewGuid().ToString("N"));
    private readonly object _placeholder = new();

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private PackCatalog Catalog()
    {
        Directory.CreateDirectory(Path.Combine(_root, "p1", "img"));
        File.WriteAllText(Path.Combine(_root, "p1", "img", "a.jpg"), "x");
        File.WriteAllText(Path.Combine(_root, "p1", "img", "b.jpg"), "x");
        File.WriteAllText(Path.Combine(_root, "p1", "img", "missing.jpg"), "x");
        File.WriteAllText(Path.Combine(_root, "p1", "pack.json"), """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "cards": [
                { "id": "a", "name": "A", "kind": "plane", "image": "img/a.jpg" },
                { "id": "b", "name": "B", "kind": "plane", "image": "img/b.jpg" },
                { "id": "m", "name": "M", "kind": "plane", "image": "img/missing.jpg" },
                { "id": "n", "name": "N", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" },
                { "id": "s", "name": "S", "kind": "plane", "image": "img/a.jpg", "scryfallId": "0000bbbb-0000-4000-8000-000000000002" } ] }
            """);
        var catalog = PackCatalog.Load(new FolderPackSource(_root, "built-in"),
            new FolderPackSource(Path.Combine(_root, "none"), "user"), BehaviourRegistry.CreateDefault());
        File.Delete(Path.Combine(_root, "p1", "img", "missing.jpg")); // deleted after load, like a user removing it
        return catalog;
    }

    private static Core.Cards.CardDef Card(PackCatalog c, string id) => c.Find("p1")!.Cards.Single(x => x.Id == "p1:" + id);

    [Fact]
    public void ImageCache_SameCard_ResolvedOnce()
    {
        var c = Catalog();
        var loads = 0;
        var bmp = new object();
        var cache = new ImageCache(c, _ => { loads++; return bmp; }, _placeholder);
        Assert.Same(bmp, cache.Get(Card(c, "a")));
        Assert.Same(bmp, cache.Get(Card(c, "a")));
        Assert.Equal(1, loads);
    }

    [Fact]
    public void ImageCache_MissingFile_Placeholder()
    {
        var c = Catalog();
        var log = new List<string>();
        var cache = new ImageCache(c, _ => throw new InvalidOperationException("must not load"), _placeholder, log.Add);
        Assert.Same(_placeholder, cache.Get(Card(c, "m")));
        Assert.Same(_placeholder, cache.Get(Card(c, "m")));
        Assert.Single(log);
    }

    [Fact]
    public void ImageCache_NoImage_PlaceholderWithoutLog()
    {
        var c = Catalog();
        var log = new List<string>();
        var cache = new ImageCache(c, _ => new object(), _placeholder, log.Add);
        Assert.Same(_placeholder, cache.Get(Card(c, "n")));
        Assert.Empty(log);
    }

    [Fact]
    public void ImageCache_CorruptFile_Placeholder()
    {
        var c = Catalog();
        var log = new List<string>();
        var loads = 0;
        var cache = new ImageCache(c, _ => { loads++; throw new InvalidDataException("bad jpeg"); }, _placeholder, log.Add);
        Assert.Same(_placeholder, cache.Get(Card(c, "a")));
        Assert.Same(_placeholder, cache.Get(Card(c, "a")));
        Assert.Equal(1, loads);
        Assert.Single(log);
        Assert.Contains("bad jpeg", log[0]);
        Assert.Contains(Path.Combine(_root, "p1", "img", "a.jpg"), log[0]); // the resolved full path
    }

    [Fact]
    public void ImageCache_LoaderReturnsNull_Placeholder()
    {
        var c = Catalog();
        var log = new List<string>();
        var cache = new ImageCache(c, _ => null, _placeholder, log.Add);
        Assert.Same(_placeholder, cache.Get(Card(c, "a")));
        Assert.Contains(Path.Combine(_root, "p1", "img", "a.jpg"), Assert.Single(log));
    }

    [Fact]
    public void ImageCache_IsPlaceholder_OnlyForThePlaceholder()
    {
        var c = Catalog();
        var bmp = new object();
        var cache = new ImageCache(c, _ => bmp, _placeholder);
        Assert.True(cache.IsPlaceholder(cache.Get(Card(c, "n"))));
        Assert.False(cache.IsPlaceholder(cache.Get(Card(c, "a"))));
    }

    private sealed class FakeBitmap(string? path = null) : IDisposable
    {
        public string? Path { get; } = path;
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void ImageCache_ReleaseUnused_DisposesOnlyUnusedImages_AndReloadsThemLater()
    {
        var c = Catalog();
        var loads = 0;
        var cache = new ImageCache(c, _ => { loads++; return new FakeBitmap(); }, _placeholder);
        var cardA = Card(c, "a");
        var cardB = Card(c, "b");
        var bitmapA = Assert.IsType<FakeBitmap>(cache.Get(cardA));
        var bitmapB = Assert.IsType<FakeBitmap>(cache.Get(cardB));

        cache.ReleaseUnused(new HashSet<string> { cardA.Id });

        Assert.False(bitmapA.Disposed);
        Assert.True(bitmapB.Disposed);
        Assert.Same(bitmapA, cache.Get(cardA));
        Assert.Equal(2, loads);
        Assert.NotSame(bitmapB, cache.Get(cardB));
        Assert.Equal(3, loads);
    }

    [Fact]
    public void ImageCache_ReleaseUnused_ForgetsScryfallMapping_SoInvalidateRaisesNoSpuriousEvent()
    {
        var c = Catalog();
        var card = Card(c, "s");
        var disk = new ScryfallDiskCache(Path.Combine(_root, "cache"));
        Assert.NotNull(disk.Store(card.ScryfallId!, TestImageBytes.Jpeg(240, 336)));
        var cache = new ImageCache(c, _ => new FakeBitmap(), _placeholder, null, disk, useScryfall: true);
        var changed = new List<string>();
        cache.ImageChanged += changed.Add;

        var first = Assert.IsType<FakeBitmap>(cache.Get(card));
        cache.ReleaseUnused(new HashSet<string>());
        Assert.True(first.Disposed);

        // The released card is no longer registered: a saved image must not invalidate/raise for it.
        cache.Invalidate(card.ScryfallId!);
        Assert.Empty(changed);

        // Reloading re-registers the card, so a later saved image invalidates it again.
        var second = Assert.IsType<FakeBitmap>(cache.Get(card));
        Assert.NotSame(first, second);
        cache.Invalidate(card.ScryfallId!);
        Assert.Equal([card.Id], changed);
        Assert.True(second.Disposed);
    }

    [Fact]
    public void ImageCache_CachedScryfallFileFailsDecode_RemovedAndFallsBackToLocal()
    {
        var c = Catalog();
        var card = Card(c, "s");
        var disk = new ScryfallDiskCache(Path.Combine(_root, "cache"));
        var synthetic = TestImageBytes.Jpeg(100, 100);
        var cached = disk.Store(card.ScryfallId!, synthetic);
        Assert.NotNull(cached);
        Assert.Equal(cached, disk.PathFor(card.ScryfallId!));

        var log = new List<string>();
        var loadPaths = new List<string>();
        var failDecodeOnce = true;
        var cache = new ImageCache(c, path =>
        {
            loadPaths.Add(path);
            if (path == cached && failDecodeOnce)
            {
                failDecodeOnce = false;
                throw new InvalidDataException("decoder rejected body");
            }
            return new FakeBitmap(path);
        }, _placeholder, log.Add, disk, useScryfall: true);

        var image = Assert.IsType<FakeBitmap>(cache.Get(card));
        var local = Path.Combine(_root, "p1", "img", "a.jpg");
        Assert.Equal(local, image.Path);
        Assert.Equal([cached!, local], loadPaths);
        Assert.False(File.Exists(cached!));
        Assert.Null(disk.PathFor(card.ScryfallId!));
        Assert.Single(log);
        Assert.Contains("decoder rejected body", log[0]);

        // The removed cache entry lets a later download refetch; invalidation then picks it up.
        var changed = new List<string>();
        cache.ImageChanged += changed.Add;
        Assert.NotNull(disk.Store(card.ScryfallId!, synthetic));
        cache.Invalidate(card.ScryfallId!);
        Assert.Equal([card.Id], changed);
        var reloaded = Assert.IsType<FakeBitmap>(cache.Get(card));
        Assert.Equal(disk.PathFor(card.ScryfallId!), reloaded.Path);
    }

    [Fact]
    public void ImageCache_CachedScryfallFileFailsDecode_NoLocalImage_RemovedAndPlaceholder()
    {
        var c = Catalog();
        var card = Card(c, "n");
        var disk = new ScryfallDiskCache(Path.Combine(_root, "cache"));
        var cached = disk.Store(card.ScryfallId!, TestImageBytes.Jpeg());
        Assert.NotNull(cached);
        var log = new List<string>();
        var cache = new ImageCache(c, _ => throw new InvalidDataException("bad cached body"), _placeholder, log.Add, disk, useScryfall: true);

        Assert.Same(_placeholder, cache.Get(card));
        Assert.False(File.Exists(cached!));
        Assert.Null(disk.PathFor(card.ScryfallId!));
        Assert.Single(log);
        Assert.Contains("bad cached body", log[0]);
    }

    [AvaloniaTheory]
    [InlineData("html")]
    [InlineData("header-only-jpeg")]
    [InlineData("header-only-png")]
    [InlineData("truncated-png")]
    [InlineData("oversize-dimension")]
    [InlineData("oversize-pixels")]
    public void ImageCache_BitmapLoaderRejectsBadImage_Placeholder(string kind)
    {
        var c = Catalog();
        var bytes = kind switch
        {
            "html" => "<html>not an image</html>"u8.ToArray(),
            "header-only-jpeg" => TestImageBytes.JpegHeaderOnly(100, 100),
            "header-only-png" => TestImageBytes.PngHeaderOnly(100, 100),
            "truncated-png" => TestImageBytes.PngMissingIend(100, 100),
            "oversize-dimension" => TestImageBytes.Jpeg(20000, 100),
            _ => TestImageBytes.Jpeg(10000, 10000),
        };
        File.WriteAllBytes(Path.Combine(_root, "p1", "img", "a.jpg"), bytes);
        var log = new List<string>();
        var cache = new ImageCache(c, p => BitmapLoader.Load(p, 1000), _placeholder, log.Add);

        Assert.Same(_placeholder, cache.Get(Card(c, "a")));
        Assert.Same(_placeholder, cache.Get(Card(c, "a")));
        Assert.Single(log);
        Assert.Contains("couldn't be loaded", log[0]);
    }

    [Fact]
    public void ImageCache_Dispose_DisposesLoadedImages_NotThePlaceholder()
    {
        var c = Catalog();
        var placeholder = new FakeBitmap();
        var bmp = new FakeBitmap();
        var cache = new ImageCache(c, _ => bmp, placeholder);
        Assert.Same(bmp, cache.Get(Card(c, "a")));
        Assert.Same(placeholder, cache.Get(Card(c, "n")));

        cache.Dispose();

        Assert.True(bmp.Disposed);
        Assert.False(placeholder.Disposed);
    }
}
