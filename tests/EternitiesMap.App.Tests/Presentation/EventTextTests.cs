using EternitiesMap.App.Presentation;
using EternitiesMap.Core.Cards;
using EternitiesMap.Core.Events;
using EternitiesMap.Core.Geometry;
using EternitiesMap.App.Tests.TestSupport;

namespace EternitiesMap.App.Tests.Presentation;

public class EventTextTests
{
    private static readonly CardDef A = TestCards.Plane("Alpha");
    private static readonly CardDef B = TestCards.Plane("Beta");

    private static void Is(string text, MessageKind kind, GameEvent e)
    {
        var m = EventText.For(e);
        Assert.NotNull(m);
        Assert.Equal(text, m!.Text);
        Assert.Equal(kind, m.Kind);
    }

    [Fact] public void PlaneRevealed_Plane() => Is("Alpha revealed", MessageKind.Info, new PlaneRevealed(A, new Coord(1, 0)));
    [Fact] public void PlaneRevealed_Phenomenon() => Is("Phenomenon Storm is on the map", MessageKind.Info, new PlaneRevealed(TestCards.Phen("Storm"), new Coord(1, 0)));
    [Fact] public void Planeswalked_One() => Is("Planeswalked to Alpha", MessageKind.Info, new Planeswalked([A], false));
    [Fact] public void Planeswalked_Hellride() => Is("Hellrode to Alpha", MessageKind.Info, new Planeswalked([A], true));
    [Fact] public void Planeswalked_Two() => Is("Planeswalked to Alpha and Beta", MessageKind.Info, new Planeswalked([A, B], false));
    [Fact] public void Planeswalked_HellrideTwo() => Is("Hellrode to Alpha and Beta", MessageKind.Info, new Planeswalked([A, B], true));
    [Fact] public void PhenomenonEncountered() => Is("Phenomenon: Storm", MessageKind.Info, new PhenomenonEncountered(TestCards.Phen("Storm")));
    [Fact] public void CountersChanged_Named() => Is("Alpha: 3 time counters", MessageKind.Info, new CountersChanged(TestCards.Plane("Alpha", "time counters"), 2, 3));
    [Fact] public void CountersChanged_Unnamed() => Is("Alpha: 3 counters", MessageKind.Info, new CountersChanged(A, 2, 3));
    [Fact] public void CountersReset() => Is("Alpha: counters reset (distance)", MessageKind.Info, new CountersReset(A, "distance"));
    [Fact] public void CardsReturned() => Is("2 distant cards returned to the deck", MessageKind.Info, new CardsReturned([A, B]));
    [Fact] public void CardsReturned_Singular() => Is("1 distant card returned to the deck", MessageKind.Info, new CardsReturned([A]));
    [Fact] public void CardsReturned_Zero() => Is("0 distant cards returned to the deck", MessageKind.Info, new CardsReturned([]));
    [Fact] public void CardsReturned_MergeTarget() => Is("1 card returned to the deck", MessageKind.Info, new CardsReturned([A], Distant: false));
    [Fact] public void DeckShuffled_IsNull() => Assert.Null(EventText.For(new DeckShuffled()));

    [Fact]
    public void DeckEmptied_IsAWarning()
    {
        var m = EventText.For(new DeckEmptied());
        Assert.Equal(new PlayerMessage("The planar deck is empty — no new planes will appear", MessageKind.Warning), m);
    }
    [Fact] public void ForcedPlaneswalk() => Is("You must planeswalk", MessageKind.Warning, new ForcedPlaneswalk(A, "You must planeswalk"));
    [Fact] public void Reminder_Info() => Is("Remember this", MessageKind.Info, new Reminder(A, "Remember this", false));
    [Fact] public void Reminder_Must() => Is("Remember this", MessageKind.MustAcknowledge, new Reminder(A, "Remember this", true));
    [Fact] public void ChaosRolled_Manual() => Is("Chaos on Alpha — resolve its chaos ability", MessageKind.Info, new ChaosRolled(A, false));
    [Fact] public void ChaosRolled_Automated_IsNull() => Assert.Null(EventText.For(new ChaosRolled(A, true)));
    [Fact] public void TurnAdvanced() => Is("Ann's turn", MessageKind.Info, new TurnAdvanced("Ann", false));
    [Fact] public void TurnAdvanced_Extra() => Is("Ann takes an extra turn", MessageKind.Info, new TurnAdvanced("Ann", true));
    [Fact] public void PlayerRemoved() => Is("Ann left the game", MessageKind.Info, new PlayerRemoved("Ann"));
    [Fact] public void ExtraTurnGranted() => Is("Ann will take an extra turn next", MessageKind.Info, new ExtraTurnGranted("Ann"));
    [Fact] public void ActivePlayerSet() => Is("Ann is now the active player", MessageKind.Info, new ActivePlayerSet("Ann"));
    [Fact] public void CardMovedInDeck_Top() => Is("Alpha put on top of the planar deck", MessageKind.Info, new CardMovedInDeck(A, true));
    [Fact] public void CardMovedInDeck_Bottom() => Is("Alpha put on bottom of the planar deck", MessageKind.Info, new CardMovedInDeck(A, false));
    [Fact] public void WalkCancelled() => Is("Planeswalk cancelled", MessageKind.Info, new WalkCancelled());
    [Fact] public void UndoPerformed() => Is("Undid: Planeswalk", MessageKind.Info, new UndoPerformed("Planeswalk"));

    [Fact]
    public void EveryEventType_IsMapped()
    {
        var factories = new Dictionary<Type, GameEvent>
        {
            [typeof(PlaneRevealed)] = new PlaneRevealed(A, Coord.Origin),
            [typeof(Planeswalked)] = new Planeswalked([A], false),
            [typeof(PhenomenonEncountered)] = new PhenomenonEncountered(A),
            [typeof(CountersChanged)] = new CountersChanged(A, 0, 1),
            [typeof(CountersReset)] = new CountersReset(A, "r"),
            [typeof(CardsReturned)] = new CardsReturned([A]),
            [typeof(DeckShuffled)] = new DeckShuffled(),
            [typeof(DeckEmptied)] = new DeckEmptied(),
            [typeof(ForcedPlaneswalk)] = new ForcedPlaneswalk(A, "m"),
            [typeof(Reminder)] = new Reminder(A, "t", false),
            [typeof(ChaosRolled)] = new ChaosRolled(A, false),
            [typeof(TurnAdvanced)] = new TurnAdvanced("p", false),
            [typeof(PlayerRemoved)] = new PlayerRemoved("p"),
            [typeof(ExtraTurnGranted)] = new ExtraTurnGranted("p"),
            [typeof(ActivePlayerSet)] = new ActivePlayerSet("p"),
            [typeof(CardMovedInDeck)] = new CardMovedInDeck(A, true),
            [typeof(WalkCancelled)] = new WalkCancelled(),
            [typeof(UndoPerformed)] = new UndoPerformed("d"),
        };
        var types = typeof(GameEvent).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(GameEvent)));
        foreach (var t in types)
        {
            Assert.True(factories.ContainsKey(t), $"No test factory for GameEvent type {t.Name}");
            EventText.For(factories[t]); // throws ArgumentOutOfRangeException when unmapped
        }
    }
}
