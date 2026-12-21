using EternitiesMap.Core;
using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Builds small real Games whose deck keeps the given order (see <see cref="StableRandom"/>).</summary>
internal static class TestGames
{
    /// <summary>
    /// Phenomenon mode Off unless <paramref name="settings"/> says otherwise. With the stable random and
    /// cards in order, Start puts cards[0] at the origin and cards[1..4] at N, S, E, W.
    /// </summary>
    public static Game Create(IEnumerable<CardDef> cards, GameSettings? settings = null,
        IReadOnlyList<string>? players = null, bool start = false)
    {
        var game = new Game([.. cards], settings ?? new GameSettings { PhenomenonMode = PhenomenonMode.Off },
            new StableRandom(), BehaviourRegistry.CreateDefault(), new NoPackSettings(), players);
        if (start && !game.Start().Ok) throw new InvalidOperationException("Test game didn't start");
        return game;
    }
}

/// <summary>Pack settings with nothing set.</summary>
internal sealed class NoPackSettings : IPackSettings
{
    public string? Get(string packId, string settingId) => null;
}

/// <summary>
/// Always returns <c>maxExclusive - 1</c>: shuffles keep the deck order, and a classic phenomenon roll
/// (99 &lt; chance) only hits at 100%.
/// </summary>
internal sealed class StableRandom : IRandom
{
    public int NextInt(int maxExclusive) => maxExclusive - 1;
}
