using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Tests.Presentation;

internal static class TestCards
{
    public static CardDef Plane(string name, string? counter = null) =>
        new("t:" + name, name, CardKind.Plane, counter, []);

    public static CardDef Phen(string name) =>
        new("t:" + name, name, CardKind.Phenomenon, null, []);
}
