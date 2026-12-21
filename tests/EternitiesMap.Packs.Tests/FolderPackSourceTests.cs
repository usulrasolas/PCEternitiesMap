using EternitiesMap.Packs.Loading;

namespace EternitiesMap.Packs.Tests;

public class FolderPackSourceTests
{
    private static IEnumerable<(string Name, bool IsDirectory)> Fake(string dir) => dir switch
    {
        "" => [("img", true), ("pack.json", false)],
        "img" => [("x.jpg", false), ("sub", true)],
        "img/sub" => [("Y.jpg", false)],
        _ => [],
    };

    [Theory]
    [InlineData("img/x.jpg", true)]
    [InlineData("img/sub/Y.jpg", true)]
    [InlineData("IMG/x.jpg", false)]
    [InlineData("img/X.jpg", false)]
    [InlineData("img/Sub/Y.jpg", false)]
    [InlineData("img/sub/y.jpg", false)]
    [InlineData("img", false)]
    [InlineData("img/x.jpg/more", false)]
    [InlineData("img//x.jpg", false)]
    public void ExactPathWalker_IsCaseSensitiveOnEverySegment(string path, bool expected) =>
        Assert.Equal(expected, ExactPathWalker.FileExists(path, Fake));

    private static string TempRoot() => Path.Combine(Path.GetTempPath(), "emap-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void FileExists_WrongCaseDirectory_IsFalse()
    {
        var root = TempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "p", "img"));
            File.WriteAllText(Path.Combine(root, "p", "pack.json"), "{}");
            File.WriteAllText(Path.Combine(root, "p", "img", "x.jpg"), "x");
            var src = new FolderPackSource(root, "user");
            Assert.True(src.FileExists("p", "img/x.jpg"));
            Assert.False(src.FileExists("p", "IMG/x.jpg"));
            Assert.False(src.FileExists("p", "img/X.jpg"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void FullPath_OutsidePack_IsNull()
    {
        var src = new FolderPackSource(TempRoot(), "user");
        Assert.Null(src.FullPath("p", "../other/x.jpg"));
        Assert.Null(src.FullPath("p", "../../x.jpg"));
        Assert.NotNull(src.FullPath("p", "img/x.jpg"));
    }

    [Fact]
    public void FullPath_InvalidPath_IsNullWithoutThrowing()
    {
        var src = new FolderPackSource(TempRoot(), "user");
        Assert.Null(src.FullPath("p", "a\0b.jpg"));
        Assert.False(src.FileExists("p", "a\0b.jpg"));
    }

    [Fact]
    public void FileExists_Symlink_IsRejected()
    {
        var root = TempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "p", "img"));
            File.WriteAllText(Path.Combine(root, "p", "pack.json"), "{}");
            var outside = Path.Combine(root, "outside.jpg");
            File.WriteAllText(outside, "x");
            var link = Path.Combine(root, "p", "img", "link.jpg");
            try { File.CreateSymbolicLink(link, outside); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return; }
            var src = new FolderPackSource(root, "user");
            Assert.False(src.FileExists("p", "img/link.jpg"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void ReadText_Missing_IsNull()
    {
        var src = new FolderPackSource(TempRoot(), "user");
        Assert.Null(src.ReadText("p", "pack.json"));
    }

    [Fact]
    public void ReadText_Unreadable_ThrowsIOException()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root" || Environment.IsPrivilegedProcess) return; // permissions not enforceable
        var root = TempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "p"));
            var file = Path.Combine(root, "p", "pack.json");
            File.WriteAllText(file, "{}");
            File.SetUnixFileMode(file, UnixFileMode.None);
            Assert.Throws<IOException>(() => new FolderPackSource(root, "user").ReadText("p", "pack.json"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Loader_UnreadableManifest_IsReadFailureNotNotFound()
    {
        var (packs, failures) = PackLoader.LoadAll(new ThrowingSource(), Core.Behaviours.BehaviourRegistry.CreateDefault());
        Assert.Empty(packs);
        Assert.Equal("pack.json couldn't be read: denied", Assert.Single(failures).Error);
    }

    [Fact]
    public void Loader_MissingBuiltInRoot_ReportsFailure()
    {
        var root = TempRoot();
        var (packs, failures) = PackLoader.LoadAll(new FolderPackSource(root, "built-in"),
            Core.Behaviours.BehaviourRegistry.CreateDefault());
        Assert.Empty(packs);
        var failure = Assert.Single(failures);
        Assert.Equal("built-in", failure.SourceName);
        Assert.Equal(root, failure.Folder);
        Assert.Equal("packs folder not found", failure.Error);
    }

    [Fact]
    public void Loader_MissingUserRoot_ReportsNoFailure()
    {
        var root = TempRoot();
        var (packs, failures) = PackLoader.LoadAll(new FolderPackSource(root, "user"),
            Core.Behaviours.BehaviourRegistry.CreateDefault());
        Assert.Empty(packs);
        Assert.Empty(failures);
    }

    [Fact]
    public void Loader_RootIsAFile_ReportsFailure()
    {
        var path = TempRoot();
        try
        {
            File.WriteAllText(path, "not a directory");
            var (packs, failures) = PackLoader.LoadAll(new FolderPackSource(path, "user"),
                Core.Behaviours.BehaviourRegistry.CreateDefault());
            Assert.Empty(packs);
            var failure = Assert.Single(failures);
            Assert.Equal("user", failure.SourceName);
            Assert.Equal(path, failure.Folder);
            Assert.Equal("packs folder is not a directory", failure.Error);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Loader_PackFoldersThrowsIOException_ReportsFailure()
    {
        var (packs, failures) = PackLoader.LoadAll(new ThrowingEnumerationSource(),
            Core.Behaviours.BehaviourRegistry.CreateDefault());
        Assert.Empty(packs);
        var failure = Assert.Single(failures);
        Assert.Equal("built-in", failure.SourceName);
        Assert.Equal("", failure.Folder);
        Assert.Equal("packs folder couldn't be read: denied", failure.Error);
    }

    private sealed class ThrowingSource : IPackSource
    {
        public string Name => "user";
        public IEnumerable<string> PackFolders() => ["f"];
        public string? ReadText(string folder, string relativePath) => throw new IOException("denied");
        public bool FileExists(string folder, string relativePath) => false;
        public IEnumerable<string> ListFiles(string folder) => [];
        public string? FullPath(string folder, string relativePath) => null;
    }

    private sealed class ThrowingEnumerationSource : IPackSource
    {
        public string Name => "built-in";
        public IEnumerable<string> PackFolders() => throw new IOException("denied");
        public string? ReadText(string folder, string relativePath) => null;
        public bool FileExists(string folder, string relativePath) => false;
        public IEnumerable<string> ListFiles(string folder) => [];
        public string? FullPath(string folder, string relativePath) => null;
    }
}
