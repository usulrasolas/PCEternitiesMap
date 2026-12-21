using EternitiesMap.Packs.Images;

namespace EternitiesMap.Packs.Tests.Images;

public sealed class ScryfallDiskCacheTests : IDisposable
{
    private const string Id = "D6DC655E-D8EF-443A-BB3E-46C7CA1555BA";
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "emap-cache-" + Guid.NewGuid().ToString("N"), "sub");

    public void Dispose()
    {
        var root = Path.GetDirectoryName(_dir)!;
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private string[] Files() => Directory.Exists(_dir) ? Directory.GetFiles(_dir) : [];

    [Fact]
    public void Cache_StoreThenPathFor()
    {
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.PathFor(Id));
        var path = cache.Store(Id, Jpeg);
        Assert.Equal(Path.Combine(_dir, "d6dc655e-d8ef-443a-bb3e-46c7ca1555ba.jpg"), path);
        Assert.Equal(Jpeg, File.ReadAllBytes(path!));
        Assert.Equal(path, cache.PathFor(Id));
        Assert.Equal(path, cache.PathFor(Id.ToLowerInvariant()));
    }

    [Fact]
    public void Cache_PngGetsPngExtension()
    {
        var cache = new ScryfallDiskCache(_dir);
        var path = cache.Store(Id, Png);
        Assert.EndsWith(".png", path);
        Assert.Equal(path, cache.PathFor(Id));
    }

    [Fact]
    public void Cache_RejectsNonImage()
    {
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.Store(Id, "<html>error</html>"u8.ToArray()));
        Assert.Null(cache.PathFor(Id));
        Assert.Empty(Files());
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("html")]
    [InlineData("truncated")]
    public void Cache_CorruptCachedFile_PathForNull(string kind)
    {
        var path = Path.Combine(_dir, "d6dc655e-d8ef-443a-bb3e-46c7ca1555ba.jpg");
        Directory.CreateDirectory(_dir);
        var bytes = kind switch
        {
            "empty" => Array.Empty<byte>(),
            "html" => "<html>error</html>"u8.ToArray(),
            _ => new byte[] { 0xFF, 0xD8 },
        };
        File.WriteAllBytes(path, bytes);
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.PathFor(Id));
    }

    [Fact]
    public void Cache_OversizeCachedFile_PathForNull()
    {
        var path = Path.Combine(_dir, "d6dc655e-d8ef-443a-bb3e-46c7ca1555ba.jpg");
        Directory.CreateDirectory(_dir);
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
        {
            stream.Write(Jpeg, 0, Jpeg.Length);
            stream.SetLength(ScryfallClient.MaxImageBytes + 1);
        }
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.PathFor(Id));
    }

    [Fact]
    public void Cache_RejectsOversize()
    {
        var cache = new ScryfallDiskCache(_dir);
        var big = new byte[ScryfallClient.MaxImageBytes + 1];
        Jpeg.CopyTo(big, 0);
        Assert.Null(cache.Store(Id, big));
        Assert.Empty(Files());
    }

    [Fact]
    public void Cache_NonGuid_Null_NoFile()
    {
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.Store("../../etc/passwd", Jpeg));
        Assert.Null(cache.PathFor("../../etc/passwd"));
        Assert.Empty(Files());
        Assert.False(Directory.Exists(_dir));
    }

    [Fact]
    public void Cache_FailedWrite_LeavesNoFinalFile()
    {
        var cache = new ScryfallDiskCache(_dir, (temp, bytes) =>
        {
            File.WriteAllBytes(temp, bytes[..2]); // partial file, then the disk "fills up"
            throw new IOException("disk full");
        });
        Assert.Null(cache.Store(Id, Jpeg));
        Assert.Null(cache.PathFor(Id));
        Assert.Empty(Files());
    }

    [Fact]
    public void Cache_Overwrite_Atomic()
    {
        var cache = new ScryfallDiskCache(_dir);
        var a = cache.Store(Id, Jpeg);
        var b = cache.Store(Id, Jpeg);
        Assert.Equal(a, b);
        Assert.Single(Files());
    }

    [Fact]
    public void Cache_NonIoWriterException_ReturnsNull_NoTempLeft()
    {
        var cache = new ScryfallDiskCache(_dir, (temp, bytes) =>
        {
            File.WriteAllBytes(temp, bytes[..2]);
            throw new InvalidOperationException("boom");
        });
        Assert.Null(cache.Store(Id, Jpeg));
        Assert.Empty(Files());
    }

    [Fact]
    public void Cache_JpgThenPng_LeavesOnlyPng()
    {
        var cache = new ScryfallDiskCache(_dir);
        cache.Store(Id, Jpeg);
        var path = cache.Store(Id, Png);
        Assert.EndsWith(".png", path);
        var files = Files();
        Assert.Single(files);
        Assert.EndsWith(".png", files[0]);
    }

    [Fact]
    public void Cache_ConcurrentStoresSameId_LeaveOneFile()
    {
        var cache = new ScryfallDiskCache(_dir);
        Parallel.For(0, 40, i => cache.Store(Id, i % 2 == 0 ? Jpeg : Png));
        Assert.NotNull(cache.PathFor(Id));
        Assert.Single(Files());
    }
}
