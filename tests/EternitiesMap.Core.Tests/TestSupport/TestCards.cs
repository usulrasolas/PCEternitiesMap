using EternitiesMap.Core.Cards;

namespace EternitiesMap.Core.Tests.TestSupport;

public static class TestCards
{
    public static CardDef Plane(string id, string? counterName = null, params BehaviourDef[] b) =>
        new($"test:{id}", id, CardKind.Plane, counterName, b);

    public static CardDef Phenomenon(string id, params BehaviourDef[] b) =>
        new($"test:{id}", id, CardKind.Phenomenon, null, b);

    public static BehaviourDef B(string type, params (string key, string value)[] p) =>
        new(type, p.ToDictionary(x => x.key, x => x.value));
}
