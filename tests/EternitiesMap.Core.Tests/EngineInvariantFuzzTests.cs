using EternitiesMap.Core.Behaviours;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.Core.Randomness;
using EternitiesMap.Core.Settings;
using EternitiesMap.Core.State;
using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

/// <summary>
/// Seeded random play against state-machine invariants: every mode, cull on/off, tracker on/off, tiny and large
/// decks, every built-in behaviour, with undo and invalid actions mixed in. Deterministic (fixed seeds), so a
/// failure names the seed and the last actions and reproduces exactly.
/// </summary>
public class EngineInvariantFuzzTests
{
    private const int Games = 400;
    private const int StepsPerGame = 150;

    private sealed class NoSettings : IPackSettings
    {
        public string? Get(string packId, string settingId) => null;
    }

    private static BehaviourDef B(string type, params (string Key, string Value)[] p) =>
        new(type, p.ToDictionary(x => x.Key, x => x.Value));

    private static CardDef Plane(string id, string? counterName = null, params BehaviourDef[] b) =>
        new($"t:{id}", id, CardKind.Plane, counterName, b);

    private static CardDef Phenomenon(string id, params BehaviourDef[] b) =>
        new($"t:{id}", id, CardKind.Phenomenon, null, b);

    private static List<CardDef> RandomCards(Random r)
    {
        var cards = new List<CardDef>();
        var planes = r.Next(1, r.Next(2) == 0 ? 8 : 40);
        for (var i = 0; i < planes; i++)
        {
            cards.Add(r.Next(12) switch
            {
                0 => Plane($"threshold{i}", "scroll",
                    B("counterOnEnter", ("amount", "1"), ("message", "m {counters}")),
                    B("counterOnUpkeep", ("amount", "1")), B("counterOnChaos", ("amount", "1")),
                    B("chaosReminder", ("message", "x")),
                    B("thresholdPlaneswalk", ("count", r.Next(1, 4).ToString()), ("resetAfter", r.Next(2) == 0 ? "true" : "false"))),
                1 => Plane($"reveal3-{i}", null, B("chaosRevealResolve", ("count", "3"))),
                2 => Plane($"scry{i}", null, B("chaosScryTop", ("count", "1"))),
                3 => Plane($"walkchaos{i}", null, B("chaosPlaneswalkThenChaos", ("message", "go"))),
                4 => Plane($"upkeep{i}", "flame", B("counterOnUpkeep", ("amount", "1"), ("message", "d")), B("onLeaveReset", ("enabled", "true"))),
                5 => Plane($"leave{i}", "pressure", B("onLeaveReminder", ("message", "{counters}"))),
                6 => Plane($"reveal1-{i}", null, B("chaosRevealResolve", ("count", "1"))),
                _ => Plane($"p{i}"),
            });
        }
        var phenomena = r.Next(0, 7);
        for (var i = 0; i < phenomena; i++)
        {
            cards.Add(r.Next(4) switch
            {
                0 => Phenomenon($"pick{i}", B("phenomenonPickToTop", ("reveal", "5"))),
                1 => Phenomenon($"merge{i}", B("phenomenonMergePlanes")),
                2 => Phenomenon($"persist{i}", B("persistUntilPlaneswalk")),
                _ => Phenomenon($"plain{i}"),
            });
        }
        return cards;
    }

    [Fact]
    public void RandomPlay_KeepsEveryInvariant()
    {
        for (var seed = 0; seed < Games; seed++)
        {
            var r = new Random(seed);
            var cards = RandomCards(r);
            var mode = (PhenomenonMode)r.Next(4);
            var settings = new GameSettings
            {
                CullDistantPlanes = r.Next(2) == 0,
                DistanceReset = r.Next(2) == 0,
                PreTranslateReset = r.Next(3) == 0,
                ResetOnReturn = r.Next(2) == 0,
                PhenomenonMode = mode,
                PhenomenonWalkChance = r.Next(3) * 50,
                PhenomenonHellrideChance = r.Next(3) * 50,
            };
            var players = r.Next(2) == 0 ? null : Enumerable.Range(0, r.Next(2, 5)).Select(i => "P" + i).ToArray();
            var game = new Game(cards, settings, new SystemRandom(seed), BehaviourRegistry.CreateDefault(), new NoSettings(), players);
            var trace = new List<string>();
            string Where() => $"seed {seed}, mode {mode}, cull {settings.CullDistantPlanes}: {string.Join(",", trace.TakeLast(12))}";

            Assert.True(game.Start().Ok, Where());
            var total = CardCount.All(game.State).Count;
            var undoStack = new List<GameState>();
            // After an undo the history may resume mid-walk, so the per-walk check waits for the next walk.
            var pickedThisWalk = false;
            var metThisWalk = new List<CardDef>();

            for (var step = 0; step < StepsPerGame; step++)
            {
                var before = game.State.Clone();
                var pending = game.State.Pending;
                ActionResult result;
                string name;
                var roll = r.Next(100);
                if (roll < 8)
                {
                    result = game.Undo();
                    trace.Add("Undo");
                    if (result.Ok)
                    {
                        Assert.True(undoStack.Count > 0, "undo succeeded with nothing to undo: " + Where());
                        Assert.True(game.State.ContentEquals(undoStack[^1]), "undo did not restore the prior state: " + Where());
                        undoStack.RemoveAt(undoStack.Count - 1);
                    }
                    else Assert.True(undoStack.Count == 0, "undo refused with history available: " + Where());
                    metThisWalk.Clear();
                    pickedThisWalk = true;
                    AssertInvariants(game, settings, total, Where);
                    continue;
                }
                if (roll < 14)
                {
                    name = "Random";
                    result = r.Next(8) switch
                    {
                        0 => game.BeginWalk(),
                        1 => game.CancelWalk(),
                        2 => game.WalkTo(new Coord(r.Next(-1, 2), r.Next(-1, 2))),
                        3 => game.RollChaos(),
                        4 => game.Choose(new[] { "done", "top", "bottom", "continue", "zzz" }[r.Next(5)]),
                        5 => game.NextTurn(),
                        6 => game.ExtraTurn(),
                        _ => game.RemovePlayer("P" + r.Next(5)),
                    };
                }
                else
                {
                    switch (pending)
                    {
                        case null:
                            switch (r.Next(10))
                            {
                                case < 4: name = "BeginWalk"; result = game.BeginWalk(); break;
                                case < 6: name = "Chaos"; result = game.RollChaos(); break;
                                case 6:
                                    var onMap = game.State.Map.Values.SelectMany(x => x).ToList();
                                    name = "Adjust"; result = game.AdjustCounter(onMap[r.Next(onMap.Count)].Id, r.Next(-2, 3));
                                    break;
                                case 7: name = "Adjust+1"; result = game.AdjustCounter(game.State.Active[0].Id, 1); break;
                                case 8: name = "NextTurn"; result = game.NextTurn(); break;
                                default:
                                    name = "Turns";
                                    result = r.Next(2) == 0 ? game.ExtraTurn() : game.SetActivePlayer("P" + r.Next(4));
                                    break;
                            }
                            break;
                        case ChoosingWalkTarget choosing:
                            if (r.Next(8) == 0) { name = "Cancel"; result = game.CancelWalk(); }
                            else
                            {
                                var targets = choosing.Targets.Concat(choosing.HellrideTargets).ToList();
                                var target = targets[r.Next(targets.Count)];
                                name = "WalkTo" + target;
                                result = game.WalkTo(target);
                                Assert.True(result.Ok, "offered walk target refused: " + Where());
                            }
                            break;
                        case AcknowledgePhenomenon:
                            name = "Continue"; result = game.Choose("continue");
                            Assert.True(result.Ok, "continue refused: " + Where());
                            break;
                        case PickOne pick:
                            name = "Pick"; result = game.Choose(pick.Options[r.Next(pick.Options.Count)].Id);
                            Assert.True(result.Ok, "offered option refused: " + Where());
                            if (mode != PhenomenonMode.Classic)
                                Assert.True(pick.Options.All(c => c.Kind == CardKind.Plane), "a phenomenon was offered as a plane: " + Where());
                            break;
                        case RevealResolve: name = "Done"; result = game.Choose("done"); break;
                        case ScryTop: name = "Scry"; result = game.Choose(r.Next(2) == 0 ? "top" : "bottom"); break;
                        default: throw new InvalidOperationException("unknown pending " + pending);
                    }
                }
                trace.Add(name + (result.Ok ? "" : "!"));

                if (!result.Ok) Assert.True(game.State.ContentEquals(before), "refused action changed state: " + Where());
                else if (!game.State.ContentEquals(before))
                {
                    undoStack.Add(before);
                    if (undoStack.Count > 20) undoStack.RemoveAt(0);
                }

                foreach (var e in result.Events)
                {
                    switch (e)
                    {
                        case PhenomenonEncountered met when mode is PhenomenonMode.Official or PhenomenonMode.OnMap:
                            if (!pickedThisWalk)
                                Assert.False(metThisWalk.Contains(met.Card), $"{met.Card.Name} encountered twice in one walk: " + Where());
                            metThisWalk.Add(met.Card);
                            break;
                        case PlaneRevealed revealed when mode != PhenomenonMode.OnMap:
                            Assert.Equal(CardKind.Plane, revealed.Card.Kind);
                            break;
                    }
                }
                if (game.State.Walk is null) { metThisWalk.Clear(); pickedThisWalk = false; }
                if (result.Events.OfType<DeckEmptied>().Any()) Assert.True(game.State.Deck.Count == 0, "DeckEmptied with cards left: " + Where());
                AssertInvariants(game, settings, total, Where);
            }
        }
    }

    private static void AssertInvariants(Game game, GameSettings settings, int total, Func<string> where)
    {
        var s = game.State;
        var mode = settings.PhenomenonMode;
        var all = CardCount.All(s);
        Assert.True(all.Count == total && all.Distinct().Count() == all.Count, "card conservation broken: " + where());
        Assert.True(s.Active.Count > 0, "no active card: " + where());
        Assert.True(s.Active.All(c => c.Kind == CardKind.Plane), "a phenomenon is active: " + where());
        if (mode != PhenomenonMode.OnMap)
            Assert.True(s.Map.Values.SelectMany(x => x).All(c => c.Kind == CardKind.Plane), "phenomenon on the map outside OnMap: " + where());
        Assert.True((s.Walk is not null) == (s.Pending is AcknowledgePhenomenon or PickOne), "Walk/Pending mismatch: " + where());
        if (s.Pending is null) Assert.True(s.ChaosQueue.Count == 0, "idle with a chaos queue: " + where());
        if (s.Pending is ChoosingWalkTarget choosing)
        {
            Assert.True(choosing.Targets.Count + choosing.HellrideTargets.Count > 0, "choosing with no targets: " + where());
            Assert.True(choosing.Targets.All(s.Map.ContainsKey), "walk target is an empty cell: " + where());
            Assert.True(!choosing.HellrideTargets.Any(s.Map.ContainsKey), "hellride target is occupied: " + where());
            if (choosing.HellrideTargets.Count > 0) Assert.True(s.Deck.Count > 0, "hellride offered with an empty deck: " + where());
        }
        if (settings.CullDistantPlanes) Assert.True(s.Map.Keys.All(k => k.Distance <= 3), "distant cell survived the cull: " + where());
        Assert.True(s.Map.Values.All(l => l.Count > 0), "empty cell list: " + where());
        Assert.True(s.Map.Where(kv => kv.Key != Coord.Origin).All(kv => kv.Value.Count <= 2), "more than two cards in a cell: " + where());
        if (s.Turns is { } turns)
        {
            Assert.True(turns.Players.Contains(turns.Active), "active player not in the order: " + where());
            if (turns.NextOverride is { } next) Assert.True(turns.Players.Contains(next), "next-turn override not in the order: " + where());
        }
        Assert.True(s.PersistentPhenomena.All(c => c.Kind == CardKind.Phenomenon), "non-phenomenon shown as persistent: " + where());
        // Idle: no orthogonal neighbour stays empty while the deck holds a card that could fill it. (Not OnMap:
        // a walk into a phenomenon that finds no plane is cancelled and leaves that cell empty by design.)
        if (s.Pending is null && s.Walk is null && mode != PhenomenonMode.OnMap)
        {
            var placeable = mode == PhenomenonMode.Official ? s.Deck.Cards.Any(c => c.Kind == CardKind.Plane) : s.Deck.Count > 0;
            if (placeable) Assert.True(Coord.Orthogonals.All(s.Map.ContainsKey), "empty neighbour while the deck could fill it: " + where());
        }
    }
}
