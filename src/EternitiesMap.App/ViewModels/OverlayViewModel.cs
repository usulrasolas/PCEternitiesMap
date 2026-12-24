using EternitiesMap.App.Presentation;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.ViewModels;

/// <summary>
/// A button on an overlay; the view binds Command with Parameter as its CommandParameter. Code tells buttons apart by
/// <paramref name="Id"/>: <paramref name="Label"/> is translated.
/// </summary>
public sealed record OverlayButton(string Id, string Label, ICommand Command, string? Parameter = null);

/// <summary>A card shown on an overlay; pickable when it has a command.</summary>
public sealed record OverlayCard(CardDef Card, object Image, ICommand? Command = null, string? Parameter = null)
{
    public string Name => Card.Name;
    public bool IsPickable => Command is not null;

    /// <summary>True when <see cref="Image"/> is the placeholder; the view draws the name over it.</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>The error card drawn in place of the image when the engine switched this card off; null otherwise.</summary>
    public ErrorCard? StandIn { get; init; }

    public bool IsStandIn => StandIn is not null;
    public bool ShowsImage => StandIn is null;
    public bool ShowsName => IsPlaceholder && StandIn is null;

    /// <summary>Screen-reader name: a switched-off card is announced as its stand-in, with the card it replaces.</summary>
    public string SpokenName => StandIn is { } standIn ? string.Format(Strings.Common_ErrorCardReplacing, standIn.Name, Card.Name) : Card.Name;
}

/// <summary>Full-screen layer over the board: a pending choice, a zoomed card or a confirmation.</summary>
public abstract class OverlayViewModel(string title, IReadOnlyList<OverlayCard> cards, IReadOnlyList<OverlayButton> buttons)
    : ViewModelBase
{
    public string Title { get; } = title;
    public IReadOnlyList<OverlayCard> Cards { get; } = cards;
    public IReadOnlyList<OverlayButton> Buttons { get; } = buttons;

    /// <summary>Zoomed cards with their counters; empty except on <see cref="ZoomOverlay"/>.</summary>
    public virtual IReadOnlyList<ZoomCard> Items => [];
}

/// <summary>PickOne: tap one of the cards (the buttons are only Undo).</summary>
public sealed class PickOverlay(string title, IReadOnlyList<OverlayCard> cards, IReadOnlyList<OverlayButton> buttons)
    : OverlayViewModel(title, cards, buttons);

/// <summary>RevealResolve: the revealed cards and Done.</summary>
public sealed class RevealOverlay(string title, IReadOnlyList<OverlayCard> cards, IReadOnlyList<OverlayButton> buttons)
    : OverlayViewModel(title, cards, buttons);

/// <summary>ScryTop: the top card with "Keep on top" / "Put on bottom".</summary>
public sealed class ScryOverlay(string title, IReadOnlyList<OverlayCard> cards, IReadOnlyList<OverlayButton> buttons)
    : OverlayViewModel(title, cards, buttons);

/// <summary>AcknowledgePhenomenon: the phenomenon (and planes it reveals) with Continue.</summary>
public sealed class AcknowledgeOverlay(string title, IReadOnlyList<OverlayCard> cards, IReadOnlyList<OverlayButton> buttons)
    : OverlayViewModel(title, cards, buttons);

/// <summary>A yes/no question that is not an engine choice (e.g. leaving the game).</summary>
public sealed class ConfirmOverlay(string title, IReadOnlyList<OverlayButton> buttons) : OverlayViewModel(title, [], buttons);

/// <summary>One zoomed card: its counters (null when it doesn't use counters) and, when it has a Scryfall id, a "Card details" link.</summary>
public sealed record ZoomCard(CardDef Card, object Image, CounterPanelItem? Counter, IRelayCommand? CardDetailsCommand)
{
    public string Name => Card.Name;
    public bool HasCounter => Counter is not null;
    public bool HasCardDetails => CardDetailsCommand is not null;
    public bool HasCounterOrDetails => HasCounter || HasCardDetails;

    /// <summary>True when <see cref="Image"/> is the placeholder; the view draws the name over it.</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>The error card drawn in place of the image when the engine switched this card off; null otherwise.</summary>
    public ErrorCard? StandIn { get; init; }

    public bool IsStandIn => StandIn is not null;
    public bool ShowsImage => StandIn is null;
    public bool ShowsName => IsPlaceholder && StandIn is null;
}

/// <summary>The card(s) of a tapped cell shown large; merged cells show both.</summary>
public sealed class ZoomOverlay(string title, IReadOnlyList<ZoomCard> items, IReadOnlyList<OverlayButton> buttons)
    : OverlayViewModel(title, [], buttons)
{
    public override IReadOnlyList<ZoomCard> Items { get; } = items;
}
