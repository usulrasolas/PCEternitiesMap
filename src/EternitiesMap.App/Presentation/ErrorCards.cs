using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EternitiesMap.App.Presentation;

/// <summary>
/// One of the error cards (designed by the project owner in PCEternitiesErrorCards): shown in place of a plain error
/// message. <see cref="Text"/> may contain the symbols {chaos}, {planeswalk} and {N} (generic mana).
/// </summary>
public sealed record ErrorCard(string Id, string Meaning, string Name, string TypeLine, string Text, string? Flavor,
    ErrorSeverity Severity = ErrorSeverity.Degraded);

/// <summary>How bad the situation a card stands for is, least to worst. A card that doesn't say is <see cref="Degraded"/>.</summary>
public enum ErrorSeverity
{
    /// <summary>Expected and not a bug (nothing enabled, a file in use): nothing to report.</summary>
    Notice,
    /// <summary>A bug the app absorbed: play goes on, and a report is saved.</summary>
    Recovered,
    /// <summary>A bug that may affect this game: the players decide whether to go on.</summary>
    Degraded,
    /// <summary>The game or the app can't be trusted any more: end the game or restart.</summary>
    Fatal,
}

/// <summary>
/// The error cards, read once from the embedded Assets/error-cards.json. Nothing here throws: these are used while
/// an error is already being handled, so a missing or damaged card file must not become a second failure.
/// </summary>
public static class ErrorCards
{
    public const string NoPlanes = "no-planes";
    public const string Unhandled = "unhandled-exception";
    public const string CriticalLogic = "critical-logic";
    public const string ExpectedException = "expected-exception";
    public const string MinorLogic = "minor-logic";
    public const string MajorLogic = "major-logic";
    public const string InvalidPlane = "invalid-plane";
    public const string InvalidPhenomenon = "invalid-phenomenon";
    public const string CriticalPlanar = "critical-planar";
    public const string CriticalPhenomenon = "critical-phenomenon";

    private const string Resource = "EternitiesMap.App.error-cards.json";

    private sealed record File([property: JsonPropertyName("cards")] List<ErrorCard?>? Cards);

    /// <summary>The bundled cards; empty when error-cards.json couldn't be read (see <see cref="LoadError"/>).</summary>
    public static IReadOnlyList<ErrorCard> All { get; }

    /// <summary>Why <see cref="All"/> is empty or short; null when every bundled card was read.</summary>
    public static string? LoadError { get; }

    static ErrorCards()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource);
            (All, LoadError) = Read(stream);
        }
        catch (Exception ex)
        {
            (All, LoadError) = ([], $"error-cards.json couldn't be opened: {ex.Message}");
        }
    }

    /// <summary>The card with this id, or <see cref="Fallback"/> for an id that isn't bundled. Never throws.</summary>
    public static ErrorCard Get(string id) => All.FirstOrDefault(c => c.Id == id) ?? Fallback(id);

    /// <summary>A plain built-in card for when the real one isn't available; it keeps the id that was asked for.</summary>
    public static ErrorCard Fallback(string? id) => new(
        string.IsNullOrWhiteSpace(id) ? "unknown-error" : id,
        "Error",
        "Something Has Gone Wrong",
        "Emblem — Error",
        "An error occurred, and the card that describes it couldn't be shown. Please note what you were doing and consider reporting this to the developers.",
        null);

    /// <summary>Reads the card file; unusable entries (no id, name, type line or text) are left out and named in the error.</summary>
    internal static (IReadOnlyList<ErrorCard> Cards, string? Error) Read(Stream? stream)
    {
        if (stream is null) return ([], "error-cards.json is not embedded");
        List<ErrorCard?>? read;
        var severities = new SeverityReader();
        try
        {
            // Read whole, so the reader can step over a severity of any shape.
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            ReadOnlySpan<byte> json = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
            if (json.StartsWith("\uFEFF"u8)) json = json[3..];
            read = JsonSerializer.Deserialize<File>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { severities },
            })?.Cards;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException or IOException)
        {
            return ([], $"error-cards.json couldn't be read: {ex.Message}");
        }
        if (read is null) return ([], "error-cards.json has no cards");
        var cards = new List<ErrorCard>();
        var skipped = 0;
        foreach (var card in read)
        {
            // Records deserialized from JSON can hold nulls the type says are impossible.
            if (card is null || string.IsNullOrWhiteSpace(card.Id) || string.IsNullOrWhiteSpace(card.Name)
                || string.IsNullOrWhiteSpace(card.TypeLine) || string.IsNullOrWhiteSpace(card.Text)
                || card.Meaning is null || cards.Any(c => c.Id == card.Id))
                skipped++;
            else
                cards.Add(card);
        }
        var problems = new List<string>();
        if (skipped > 0) problems.Add($"{skipped} unusable or duplicate card(s) left out");
        if (severities.Unknown > 0) problems.Add($"{severities.Unknown} unknown severity value(s) read as degraded");
        return (cards, problems.Count == 0 ? null : "error-cards.json: " + string.Join("; ", problems));
    }

    /// <summary>
    /// Reads a severity by its exact name in any letter case. Anything else (a number, null, a misspelling, a list)
    /// is <see cref="ErrorSeverity.Degraded"/> for that card alone and is counted: one bad value must not cost the
    /// app all its cards.
    /// </summary>
    private sealed class SeverityReader : JsonConverter<ErrorSeverity>
    {
        public int Unknown { get; private set; }

        public override bool HandleNull => true;

        public override ErrorSeverity Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && reader.GetString()?.Trim() is { } text)
            {
                foreach (var severity in Enum.GetValues<ErrorSeverity>())
                    if (string.Equals(severity.ToString(), text, StringComparison.OrdinalIgnoreCase)) return severity;
            }
            else
            {
                reader.Skip(); // an object or array: step over all of it
            }
            Unknown++;
            return ErrorSeverity.Degraded;
        }

        public override void Write(Utf8JsonWriter writer, ErrorSeverity value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString().ToLowerInvariant());
    }
}
