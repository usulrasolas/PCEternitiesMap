using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.Controls;

public partial class ErrorCardView : UserControl
{
    private static readonly Regex Symbol = new(@"\{(chaos|planeswalk|\d+)\}", RegexOptions.CultureInvariant);

    public ErrorCardView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => BuildRules();
    }

    /// <summary>The rules text with {chaos} / {planeswalk} drawn as the vector symbols and {N} as a mana pip.</summary>
    private void BuildRules()
    {
        var rules = this.FindControl<TextBlock>("ErrorRules")!;
        rules.Inlines = [];
        if (DataContext is not ErrorCard card) return;
        var at = 0;
        foreach (Match m in Symbol.Matches(card.Text))
        {
            if (m.Index > at) rules.Inlines.Add(new Run(card.Text[at..m.Index]));
            rules.Inlines.Add(new InlineUIContainer(SymbolFor(m.Groups[1].Value)) { BaselineAlignment = BaselineAlignment.Center });
            at = m.Index + m.Length;
        }
        if (at < card.Text.Length) rules.Inlines.Add(new Run(card.Text[at..]));
    }

    private Control SymbolFor(string name)
    {
        if (name is "chaos" or "planeswalk")
        {
            var path = new Avalonia.Controls.Shapes.Path
            {
                Classes = { "inlinesymbol" },
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
            };
            // Resolved once the card is in the visual tree (the theme's geometry resources aren't reachable before).
            path.Bind(Avalonia.Controls.Shapes.Path.DataProperty,
                path.GetResourceObservable(name == "chaos" ? "ChaosSymbol" : "PlaneswalkerSymbol", v => v as Geometry));
            return path;
        }
        return new Border { Classes = { "manapip" }, Child = new TextBlock { Text = name } };
    }
}
