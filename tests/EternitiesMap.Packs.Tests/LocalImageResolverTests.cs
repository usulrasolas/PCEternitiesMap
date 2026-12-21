using EternitiesMap.Core.Behaviours;
using EternitiesMap.Packs.Images;

namespace EternitiesMap.Packs.Tests;

public sealed class LocalImageResolverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "emap-img-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private PackCatalog Catalog()
    {
        var dir = Path.Combine(_root, "p1", "img");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.jpg"), "x");
        File.WriteAllText(Path.Combine(_root, "p1", "pack.json"), """
            { "formatVersion": 1, "id": "p1", "name": "P1", "defaultEnabled": true,
              "cards": [
                { "id": "a", "name": "A", "kind": "plane", "image": "img/a.jpg" },
                { "id": "s", "name": "S", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" } ] }
            """);
        return PackCatalog.Load(new Loading.FolderPackSource(_root, "built-in"),
            new Tests.TestSupport.InMemoryPackSource("user"), BehaviourRegistry.CreateDefault());
    }

    [Fact]
    public void Resolve_LocalImage_FullPath()
    {
        var c = Catalog();
        var card = c.Find("p1")!.Cards.Single(x => x.Id == "p1:a");
        var path = new LocalImageResolver(c).Resolve(card);
        Assert.Equal(Path.GetFullPath(Path.Combine(_root, "p1", "img", "a.jpg")), path);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Resolve_ScryfallOnlyCard_Null()
    {
        var c = Catalog();
        var card = c.Find("p1")!.Cards.Single(x => x.Id == "p1:s");
        Assert.Null(new LocalImageResolver(c).Resolve(card));
    }

    [Fact]
    public void Resolve_FileMissingOnDisk_Null()
    {
        var c = Catalog();
        File.Delete(Path.Combine(_root, "p1", "img", "a.jpg"));
        var card = c.Find("p1")!.Cards.Single(x => x.Id == "p1:a");
        Assert.Null(new LocalImageResolver(c).Resolve(card));
    }
}
