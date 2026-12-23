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

    [Theory]
    [InlineData("..")]
    [InlineData("../p")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("/")]
    [InlineData("C:\\temp")]
    public void FolderTraversalOrSeparators_AreRejectedEverywhere(string folder)
    {
        var src = new FolderPackSource(TempRoot(), "user");
        Assert.Null(src.FullPath(folder, "pack.json"));
        Assert.Null(src.FullPath(folder, "img/x.jpg"));
        Assert.Null(src.ReadText(folder, "pack.json"));
        Assert.False(src.FileExists(folder, "pack.json"));
        Assert.False(src.FileExists(folder, "img/x.jpg"));
    }

    [Fact]
    public void Folder_RootedPathFromPlatform_IsRejected()
    {
        var src = new FolderPackSource(TempRoot(), "user");
        var rooted = Path.GetTempPath();
        Assert.Null(src.FullPath(rooted, "pack.json"));
        Assert.Null(src.ReadText(rooted, "pack.json"));
        Assert.False(src.FileExists(rooted, "pack.json"));
    }

    [Fact]
    public void PackJson_UppercaseName_IsSkippedWithAReasonOnEveryPlatform()
    {
        var root = TempRoot();
        try
        {
            var dir = Path.Combine(root, "upper");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "PACK.JSON"), "{}");
            var src = new FolderPackSource(root, "user");
            Assert.Empty(src.PackFolders());
            var skipped = Assert.Single(src.TakeEnumerationFailures());
            Assert.Equal("upper", skipped.Folder);
            Assert.Equal("\"PACK.JSON\" must be named pack.json (lower case)", skipped.Error);
            Assert.Null(src.ReadText("upper", "pack.json"));
            Assert.False(src.FileExists("upper", "pack.json"));
            var (packs, failures) = PackLoader.LoadAll(src, Core.Behaviours.BehaviourRegistry.CreateDefault());
            Assert.Empty(packs);
            Assert.Single(failures);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void SymlinkPackFolder_IsRejected()
    {
        var root = TempRoot();
        try
        {
            var real = Path.Combine(root, "real-pack");
            Directory.CreateDirectory(real);
            File.WriteAllText(Path.Combine(real, "pack.json"), "{}");
            if (!TryCreateDirectoryLink(Path.Combine(root, "link-pack"), real)) return;
            var src = new FolderPackSource(root, "user");
            Assert.Equal(["real-pack"], src.PackFolders());
            Assert.Null(src.ReadText("link-pack", "pack.json"));
            Assert.False(src.FileExists("link-pack", "pack.json"));
            Assert.Null(src.FullPath("link-pack", "pack.json"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void SymlinkPackJson_IsNotTreatedAsManifest()
    {
        var root = TempRoot();
        var outside = TempRoot();
        try
        {
            Directory.CreateDirectory(outside);
            var target = Path.Combine(outside, "real.json");
            File.WriteAllText(target, "{}");
            var dir = Path.Combine(root, "linked-manifest");
            Directory.CreateDirectory(dir);
            if (!TryCreateFileLink(Path.Combine(dir, "pack.json"), target)) return;
            var src = new FolderPackSource(root, "user");
            Assert.Empty(src.PackFolders());
            Assert.Null(src.ReadText("linked-manifest", "pack.json"));
            Assert.False(src.FileExists("linked-manifest", "pack.json"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (Directory.Exists(outside)) Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void SymlinkIntermediateDirectory_IsRejected()
    {
        var root = TempRoot();
        var outside = TempRoot();
        try
        {
            var dir = Path.Combine(root, "p");
            Directory.CreateDirectory(Path.Combine(dir, "img"));
            File.WriteAllText(Path.Combine(dir, "pack.json"), "{}");
            File.WriteAllText(Path.Combine(dir, "img", "ok.jpg"), "ok");
            Directory.CreateDirectory(outside);
            File.WriteAllText(Path.Combine(outside, "x.jpg"), "x");
            if (!TryCreateDirectoryLink(Path.Combine(dir, "linked"), outside)) return;
            var src = new FolderPackSource(root, "user");
            Assert.Equal(["p"], src.PackFolders());
            Assert.True(src.FileExists("p", "img/ok.jpg"));
            Assert.False(src.FileExists("p", "img/nothing.jpg"));
            Assert.False(src.FileExists("p", "linked/x.jpg"));
            Assert.Null(src.ReadText("p", "linked/x.jpg"));
            Assert.Null(src.FullPath("p", "linked/x.jpg"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (Directory.Exists(outside)) Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void Loader_OversizedManifest_IsReadFailure()
    {
        var root = TempRoot();
        try
        {
            var dir = Path.Combine(root, "big");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "pack.json"), new string(' ', Manifest.ManifestReader.MaxManifestBytes + 1));
            var (packs, failures) = PackLoader.LoadAll(new FolderPackSource(root, "user"),
                Core.Behaviours.BehaviourRegistry.CreateDefault());
            Assert.Empty(packs);
            var failure = Assert.Single(failures);
            Assert.Equal("big", failure.Folder);
            Assert.Contains("pack.json couldn't be read", failure.Error);
            Assert.Contains("too large", failure.Error);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Loader_UnreadableRoot_ReportsFailureNotNullFound()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root" || Environment.IsPrivilegedProcess) return;
        var root = TempRoot();
        try
        {
            Directory.CreateDirectory(root);
            File.SetUnixFileMode(root, UnixFileMode.None);
            var (packs, failures) = PackLoader.LoadAll(new FolderPackSource(root, "user"),
                Core.Behaviours.BehaviourRegistry.CreateDefault());
            Assert.Empty(packs);
            var failure = Assert.Single(failures);
            Assert.Equal(root, failure.Folder);
            Assert.StartsWith("packs folder couldn't be read:", failure.Error);
            Assert.DoesNotContain("not found", failure.Error);
        }
        finally
        {
            try { File.SetUnixFileMode(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Loader_UnreadablePackFolder_ReportsFailureNotNullFound()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root" || Environment.IsPrivilegedProcess) return;
        var root = TempRoot();
        var pack = Path.Combine(root, "p");
        try
        {
            Directory.CreateDirectory(pack);
            File.WriteAllText(Path.Combine(pack, "pack.json"), "{}");
            File.SetUnixFileMode(pack, UnixFileMode.None);
            var (packs, failures) = PackLoader.LoadAll(new FolderPackSource(root, "user"),
                Core.Behaviours.BehaviourRegistry.CreateDefault());
            Assert.Empty(packs);
            var failure = Assert.Single(failures);
            Assert.Equal("p", failure.Folder);
            Assert.StartsWith("pack folder couldn't be read:", failure.Error);
            Assert.DoesNotContain("not found", failure.Error);
        }
        finally
        {
            try { File.SetUnixFileMode(pack, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static bool TryCreateDirectoryLink(string link, string target)
    {
        try { Directory.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return false; }
    }

    private static bool TryCreateFileLink(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return false; }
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

    [Fact]
    public void PackFolders_PackOneLevelTooDeep_IsSkippedWithAReason()
    {
        var root = TempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "wrapper", "inner"));
            File.WriteAllText(Path.Combine(root, "wrapper", "inner", "pack.json"), "{}");
            Directory.CreateDirectory(Path.Combine(root, "notes"));
            File.WriteAllText(Path.Combine(root, "notes", "readme.txt"), "not a pack");
            var src = new FolderPackSource(root, "user");
            Assert.Empty(src.PackFolders());
            var skipped = Assert.Single(src.TakeEnumerationFailures());
            Assert.Equal("wrapper", skipped.Folder);
            Assert.Equal("pack.json is inside \"inner\"; move that folder's contents up one level", skipped.Error);
        }
        finally { Directory.Delete(root, true); }
    }
}
