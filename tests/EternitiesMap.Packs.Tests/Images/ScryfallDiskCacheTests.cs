using EternitiesMap.Packs.Images;

namespace EternitiesMap.Packs.Tests.Images;

public sealed class ScryfallDiskCacheTests : IDisposable
{
    private const string Id = "D6DC655E-D8EF-443A-BB3E-46C7CA1555BA";
    private static readonly string Stem = Guid.Parse(Id).ToString("D");
    private static readonly byte[] Jpeg = TestImages.Jpeg();
    private static readonly byte[] Png = TestImages.Png();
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
        Assert.Equal(Png, File.ReadAllBytes(path!));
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
    [InlineData("header-only-jpeg")]
    [InlineData("header-only-png")]
    [InlineData("jpeg-missing-eoi")]
    [InlineData("png-missing-iend")]
    [InlineData("jpeg-no-dimensions")]
    [InlineData("png-no-dimensions")]
    public void Cache_CorruptCachedFile_PathForNull(string kind)
    {
        var path = Path.Combine(_dir, Stem + ".jpg");
        Directory.CreateDirectory(_dir);
        var bytes = kind switch
        {
            "empty" => Array.Empty<byte>(),
            "html" => "<html>error</html>"u8.ToArray(),
            "truncated" => new byte[] { 0xFF, 0xD8 },
            "header-only-jpeg" => TestImages.JpegHeaderOnly(100, 100),
            "header-only-png" => TestImages.PngHeaderOnly(100, 100),
            "jpeg-missing-eoi" => TestImages.Jpeg()[..^2],
            "png-missing-iend" => TestImages.PngMissingIend(),
            "jpeg-no-dimensions" => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 1, 2, 3, 4, 0xFF, 0xD9 },
            _ => TestImages.PngHeaderOnly(0, 0),
        };
        File.WriteAllBytes(path, bytes);
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.PathFor(Id));
    }

    [Theory]
    [InlineData("jpeg-oversize-dimension")]
    [InlineData("jpeg-oversize-pixels")]
    [InlineData("png-oversize-dimension")]
    [InlineData("png-oversize-pixels")]
    public void Cache_BombDimensions_StoreAndPathForRejected(string kind)
    {
        var bytes = kind switch
        {
            "jpeg-oversize-dimension" => TestImages.Jpeg(ImageBytes.MaxDimension + 1, 100),
            "jpeg-oversize-pixels" => TestImages.Jpeg(10000, 10000),
            "png-oversize-dimension" => TestImages.Png(100, ImageBytes.MaxDimension + 1),
            _ => TestImages.Png(10000, 10000),
        };
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.Store(Id, bytes));
        Assert.Empty(Files());
        Assert.Null(cache.PathFor(Id));

        var path = Path.Combine(_dir, Stem + ".jpg");
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(path, bytes);
        Assert.Null(cache.PathFor(Id));
    }

    [Theory]
    [InlineData("header-only-jpeg")]
    [InlineData("header-only-png")]
    [InlineData("jpeg-missing-eoi")]
    [InlineData("png-missing-iend")]
    public void Cache_Store_RejectsHeaderOnlyOrTruncated(string kind)
    {
        var bytes = kind switch
        {
            "header-only-jpeg" => TestImages.JpegHeaderOnly(100, 100),
            "header-only-png" => TestImages.PngHeaderOnly(100, 100),
            "jpeg-missing-eoi" => TestImages.Jpeg()[..^2],
            _ => TestImages.PngMissingIend(),
        };
        var cache = new ScryfallDiskCache(_dir);
        Assert.Null(cache.Store(Id, bytes));
        Assert.Empty(Files());
    }

    [Fact]
    public void Cache_OversizeCachedFile_PathForNull()
    {
        var path = Path.Combine(_dir, Stem + ".jpg");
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
        Assert.False(cache.Remove("../../etc/passwd"));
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
    public void Cache_PngThenJpg_LeavesOnlyJpg()
    {
        var cache = new ScryfallDiskCache(_dir);
        cache.Store(Id, Png);
        var path = cache.Store(Id, Jpeg);
        Assert.EndsWith(".jpg", path);
        var files = Files();
        Assert.Single(files);
        Assert.EndsWith(".jpg", files[0]);
        Assert.Equal(path, cache.PathFor(Id));
    }

    [Fact]
    public void Cache_BothValidExtensionsExist_PathForChoosesNewest()
    {
        Directory.CreateDirectory(_dir);
        var jpg = Path.Combine(_dir, Stem + ".jpg");
        var png = Path.Combine(_dir, Stem + ".png");
        File.WriteAllBytes(jpg, Jpeg);
        File.WriteAllBytes(png, Png);
        File.SetLastWriteTimeUtc(jpg, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(png, new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc));
        var cache = new ScryfallDiskCache(_dir);
        Assert.Equal(png, cache.PathFor(Id));

        // Newer file corrupt: fall back to the older valid one rather than whichever extension is checked first.
        File.WriteAllBytes(png, "<html>broken</html>"u8.ToArray());
        File.SetLastWriteTimeUtc(jpg, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(jpg, cache.PathFor(Id));
    }

    [Fact]
    public void Cache_Construction_SweepsStaleTempFiles_ButNotFreshOnes()
    {
        Directory.CreateDirectory(_dir);
        var stale = Path.Combine(_dir, "abc.def.tmp");
        var fresh = Path.Combine(_dir, "in-flight.tmp"); // another running instance's download
        var unrelated = Path.Combine(_dir, "keep.txt");
        File.WriteAllBytes(stale, [1, 2, 3]);
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow - ScryfallDiskCache.StaleTempAge - TimeSpan.FromMinutes(1));
        File.WriteAllBytes(fresh, [1, 2, 3]);
        File.WriteAllBytes(unrelated, [1]);
        _ = new ScryfallDiskCache(_dir);
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(unrelated));
    }

    [Fact]
    public void Cache_Store_LeavesOtherTempFilesAlone()
    {
        var cache = new ScryfallDiskCache(_dir);
        Directory.CreateDirectory(_dir);
        var other = Path.Combine(_dir, "other-instance.tmp");
        File.WriteAllBytes(other, [1, 2, 3]);
        var path = cache.Store(Id, Jpeg);
        Assert.NotNull(path);
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Cache_SizeTrimAndClear()
    {
        var cache = new ScryfallDiskCache(_dir);
        Assert.Equal(0, cache.SizeBytes());
        var ids = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid().ToString("D")).ToArray();
        var paths = ids.Select(id => cache.Store(id, Jpeg)!).ToArray();
        for (var i = 0; i < paths.Length; i++) File.SetLastWriteTimeUtc(paths[i], DateTime.UtcNow.AddMinutes(i - 10));
        Assert.Equal(3L * Jpeg.Length, cache.SizeBytes());

        // Room for two: the least recently written one goes.
        Assert.Equal(1, cache.Trim(2L * Jpeg.Length));
        Assert.False(File.Exists(paths[0]));
        Assert.True(File.Exists(paths[1]) && File.Exists(paths[2]));
        Assert.Equal(0, cache.Trim()); // well under the default cap

        Assert.Equal(2, cache.Clear());
        Assert.Equal(0, cache.SizeBytes());
        Assert.Null(cache.PathFor(ids[2]));
    }

    [Fact]
    public void Cache_Remove_DeletesBothExtensions()
    {
        var cache = new ScryfallDiskCache(_dir);
        var jpg = Path.Combine(_dir, Stem + ".jpg");
        var png = Path.Combine(_dir, Stem + ".png");
        Directory.CreateDirectory(_dir);
        File.WriteAllBytes(jpg, Jpeg);
        File.WriteAllBytes(png, Png);
        Assert.True(cache.Remove(Id));
        Assert.False(File.Exists(jpg));
        Assert.False(File.Exists(png));
        Assert.Null(cache.PathFor(Id));
        Assert.False(cache.Remove(Id));

        var stored = cache.Store(Id.ToUpperInvariant(), Jpeg);
        Assert.NotNull(stored);
        Assert.True(cache.Remove(Id.ToLowerInvariant()));
        Assert.False(File.Exists(stored));
        Assert.False(cache.Remove(Id));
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
