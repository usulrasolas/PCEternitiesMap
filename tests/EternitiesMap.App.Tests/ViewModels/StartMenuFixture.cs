using EternitiesMap.App.Services;
using EternitiesMap.App.ViewModels;
using EternitiesMap.Core;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Packs.Settings;

namespace EternitiesMap.App.Tests.ViewModels;

/// <summary>Temp pack folders, a fake settings store and a recording link opener for start-menu tests.</summary>
public sealed class StartMenuFixture : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "emap-menu-" + Guid.NewGuid().ToString("N"));
    public string BuiltIn => Path.Combine(_root, "packs");
    public string User => Path.Combine(_root, "user");
    public FakeStore Store { get; set; } = new();
    public FakeLinks Links { get; } = new();
    public List<Game> Started { get; } = [];
    public StartMenuFixture() => Directory.CreateDirectory(BuiltIn);

    /// <summary>The Start events handed over with each started game.</summary>
    public List<IReadOnlyList<GameEvent>> StartEvents { get; } = [];

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    public void WritePack(string root, string folder, string json)
    {
        Directory.CreateDirectory(Path.Combine(root, folder));
        File.WriteAllText(Path.Combine(root, folder, "pack.json"), json);
    }

    public static string Pack(string id, bool defaultEnabled = true, string extra = "", string? cards = null) =>
        $$"""
        { "formatVersion": 1, "id": "{{id}}", "name": "Pack {{id}}", "defaultEnabled": {{(defaultEnabled ? "true" : "false")}} {{extra}},
          "cards": [ {{cards ?? """{ "id": "a", "name": "A", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000001" }, { "id": "b", "name": "B", "kind": "plane", "scryfallId": "0000aaaa-0000-4000-8000-000000000002" }"""}} ] }
        """;

    public AppServices Services() => AppServices.Load(BuiltIn, User, Store);

    public StartMenuViewModel Menu(AppServices? services = null, IRandom? random = null,
        Action<Game, AppServices, IReadOnlyList<GameEvent>>? onStart = null) =>
        new(services ?? Services(), Links, onStart ?? ((g, _, e) =>
        {
            Started.Add(g);
            StartEvents.Add(e);
        }), User, random ?? new SystemRandom(1));

    public sealed class FakeStore(UserSettings? settings = null, Exception? saveError = null) : IUserSettingsStore
    {
        public UserSettings? Saved { get; private set; }
        public int Saves { get; private set; }

        /// <summary>Thrown by every save while set.</summary>
        public Exception? SaveError { get; set; } = saveError;

        public (UserSettings Settings, string? Warning) Load() => (settings ?? new UserSettings(), null);

        public void Save(UserSettings s)
        {
            if (SaveError is not null) throw SaveError;
            Saved = s;
            Saves++;
        }
    }

    public sealed class FakeLinks : ILinkOpener
    {
        public List<Uri> Opened { get; } = [];
        public List<string> OpenedFolders { get; } = [];

        /// <summary>What every launch reports (false: the system couldn't open it).</summary>
        public bool Succeeds { get; set; } = true;

        public Task<bool> OpenAsync(Uri uri)
        {
            Opened.Add(uri);
            return Task.FromResult(Succeeds);
        }

        public Task<bool> OpenFolderAsync(string path)
        {
            OpenedFolders.Add(path);
            return Task.FromResult(Succeeds);
        }
    }
}

/// <summary>Always returns the given value (clamped into range), recording the bound it was asked for.</summary>
public sealed class FixedRandom(int value) : IRandom
{
    public List<int> Bounds { get; } = [];

    public int NextInt(int maxExclusive)
    {
        Bounds.Add(maxExclusive);
        return Math.Min(value, maxExclusive - 1);
    }
}
