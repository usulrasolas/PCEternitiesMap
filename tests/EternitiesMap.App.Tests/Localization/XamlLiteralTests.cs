using System.Xml.Linq;

namespace EternitiesMap.App.Tests.Localization;

/// <summary>View text comes from Strings.resx: a literal in the markup would never be translated.</summary>
public class XamlLiteralTests
{
    private static readonly string[] TextAttributes = ["Text", "Content", "Header", "PlaceholderText", "ToolTip.Tip", "Title"];

    [Fact]
    public void ViewsContainNoLiteralText()
    {
        var root = Path.Combine(RepoRoot.Path, "src", "EternitiesMap.App");
        var hits = new List<string>();
        foreach (var folder in new[] { "Views", "Controls" })
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.axaml"))
        {
            // Error cards stay English (design spec).
            if (Path.GetFileName(file) == "ErrorCardView.axaml") continue;
            foreach (var element in XDocument.Load(file).Descendants())
            foreach (var attribute in element.Attributes())
            {
                var value = attribute.Value;
                if (!TextAttributes.Contains(attribute.Name.LocalName) || value.StartsWith('{')) continue;
                if (value != "Eternities Map" && value.Any(char.IsLetter))
                    hits.Add($"{Path.GetFileName(file)}: {element.Name.LocalName} {attribute.Name.LocalName}=\"{value}\"");
            }
        }
        Assert.True(hits.Count == 0, "Literal text in views:\n" + string.Join("\n", hits));
    }
}
