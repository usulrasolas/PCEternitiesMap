using EternitiesMap.Packs.Loading;

namespace EternitiesMap.Packs.Tests.TestSupport;

/// <summary>Case-sensitive in-memory source regardless of OS. folder → (relative path → text).</summary>
public sealed class InMemoryPackSource(string name = "user") : IPackSource
{
    private readonly Dictionary<string, Dictionary<string, string>> _folders = [];

    public string Name => name;

    public InMemoryPackSource Add(string folder, string packJson, params string[] files)
    {
        _folders[folder] = new Dictionary<string, string>(StringComparer.Ordinal) { ["pack.json"] = packJson };
        foreach (var f in files) _folders[folder][f] = "";
        return this;
    }

    public IEnumerable<string> PackFolders() => _folders.Keys;

    public string? ReadText(string folder, string relativePath) =>
        _folders.TryGetValue(folder, out var f) && f.TryGetValue(relativePath, out var t) ? t : null;

    public bool FileExists(string folder, string relativePath) =>
        _folders.TryGetValue(folder, out var f) && f.ContainsKey(relativePath);

    public IEnumerable<string> ListFiles(string folder) =>
        _folders.TryGetValue(folder, out var f) ? f.Keys : [];

    public string? FullPath(string folder, string relativePath) => null;
}
