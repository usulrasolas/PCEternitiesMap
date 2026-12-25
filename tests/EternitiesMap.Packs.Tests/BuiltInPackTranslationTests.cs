using System.Text.Json;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

/// <summary>Every built-in pack translates all the text it shows (card names stay as printed on the images).</summary>
public class BuiltInPackTranslationTests
{
    [Theory]
    [InlineData("es")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("ja")]
    public void EveryShownStringIsTranslated(string language)
    {
        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(RepoPaths.BuiltInPacks, "pack.json", SearchOption.AllDirectories))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            var id = root.GetProperty("id").GetString();
            var t = root.TryGetProperty("strings", out var all) && all.TryGetProperty(language, out var entry) ? entry : default;
            bool Has(string section, string key) => t.ValueKind == JsonValueKind.Object
                && t.TryGetProperty(section, out var map) && map.TryGetProperty(key, out _);
            void Need(string section, string key)
            {
                if (!Has(section, key)) missing.Add($"{id}: {section}: {key}");
            }

            if (t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("description", out _)) missing.Add($"{id}: description");
            // pack.json leaves an empty list out altogether.
            foreach (var section in new[] { "options", "settings" })
                if (root.TryGetProperty(section, out var list))
                    foreach (var item in list.EnumerateArray()) Need(section, item.GetProperty("id").GetString()!);
            foreach (var card in root.GetProperty("cards").EnumerateArray())
            {
                if (card.TryGetProperty("counterName", out var counter)) Need("counters", counter.GetString()!);
                if (!card.TryGetProperty("behaviours", out var behaviours)) continue;
                foreach (var b in behaviours.EnumerateArray())
                    if (b.TryGetProperty("message", out var message)) Need("messages", message.GetString()!);
            }
        }
        Assert.True(missing.Count == 0, string.Join("\n", missing.Distinct()));
    }
}
