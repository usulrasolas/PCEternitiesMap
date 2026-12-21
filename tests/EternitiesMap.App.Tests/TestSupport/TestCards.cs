using EternitiesMap.Core.Cards;

namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>Small CardDefs for App tests: ids are "t:" + name.</summary>
internal static class TestCards
{
    public static CardDef Plane(string name, string? counter = null, params BehaviourDef[] behaviours) =>
        new("t:" + name, name, CardKind.Plane, counter, behaviours);

    public static CardDef Phen(string name, params BehaviourDef[] behaviours) =>
        new("t:" + name, name, CardKind.Phenomenon, null, behaviours);

    public static BehaviourDef B(string type, params (string Key, string Value)[] p) =>
        new(type, p.ToDictionary(x => x.Key, x => x.Value));

    /// <summary>Planes named prefix0, prefix1, … with no behaviours.</summary>
    public static IEnumerable<CardDef> Planes(int count, string prefix = "P", int from = 0) =>
        Enumerable.Range(from, count).Select(i => Plane(prefix + i));
}
