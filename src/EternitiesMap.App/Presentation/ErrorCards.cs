using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EternitiesMap.App.Presentation;

/// <summary>
/// One of the error cards (designed by the project owner in PCEternitiesErrorCards): shown in place of a plain error
/// message. <see cref="Text"/> may contain the symbols {chaos}, {planeswalk} and {N} (generic mana).
/// </summary>
public sealed record ErrorCard(string Id, string Meaning, string Name, string TypeLine, string Text, string? Flavor);

/// <summary>The error cards, read once from the embedded Assets/error-cards.json.</summary>
public static class ErrorCards
{
    public const string NoPlanes = "no-planes";
    public const string Unhandled = "unhandled-exception";
    public const string CriticalLogic = "critical-logic";
    public const string ExpectedException = "expected-exception";

    private sealed record File([property: JsonPropertyName("cards")] List<ErrorCard> Cards);

    public static IReadOnlyList<ErrorCard> All { get; } = Load();

    public static ErrorCard Get(string id) =>
        All.FirstOrDefault(c => c.Id == id) ?? throw new ArgumentException($"No error card '{id}'", nameof(id));

    private static List<ErrorCard> Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("EternitiesMap.App.error-cards.json")
            ?? throw new InvalidOperationException("error-cards.json is not embedded");
        var file = JsonSerializer.Deserialize<File>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("error-cards.json is empty");
        return file.Cards;
    }
}
