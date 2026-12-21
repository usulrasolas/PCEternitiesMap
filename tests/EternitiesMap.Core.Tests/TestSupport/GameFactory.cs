using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;

namespace EternitiesMap.Core.Tests.TestSupport;

public static class GameFactory
{
    public static Game Create(IEnumerable<CardDef> cards, GameSettings? settings = null, IRandom? random = null,
        IReadOnlyList<string>? players = null, IDictionary<string, string>? packSettings = null,
        BehaviourRegistry? registry = null) =>
        new([.. cards], settings ?? new GameSettings(), random ?? new SystemRandom(1),
            registry ?? BehaviourRegistry.CreateDefault(), new DictPackSettings(packSettings), players);

    private sealed class DictPackSettings(IDictionary<string, string>? values) : IPackSettings
    {
        // Key format: "<packId>/<settingId>"
        public string? Get(string packId, string settingId) =>
            values is not null && values.TryGetValue($"{packId}/{settingId}", out var v) ? v : null;
    }
}
