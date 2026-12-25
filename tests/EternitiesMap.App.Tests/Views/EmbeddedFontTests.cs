using System.Security.Cryptography;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.VisualTree;
using EternitiesMap.App.Views;

namespace EternitiesMap.App.Tests.Views;

public sealed class EmbeddedFontTests
{
    // SHA-256 of the LF-normalised OFL.txt bundled with the app (copyright header + verbatim OFL 1.1).
    private const string ExpectedOflSha256 = "960e7da0fe88921a134249f5a45c9d487bfdb4010cacc0e39924bd5dc3694a48";
    // SHA-256 of the canonical SIL Open Font License 1.1 body from "SIL OPEN FONT LICENSE Version 1.1" on.
    private const string ExpectedCanonicalOflSha256 = "88a0503e6d80f85b598096e466c211627d2c546cb50f32a7fd56f11970e9e7fd";

    private static FontFamily Resource(string key)
    {
        Assert.True(Application.Current!.TryFindResource(key, out var value), key);
        return Assert.IsType<FontFamily>(value);
    }

    [AvaloniaTheory]
    [InlineData("TitleFont", "Planewalker")]
    [InlineData("SymbolFont", "Planewalker Dings")]
    public void FontResources_ResolveToTheEmbeddedFace_NotAFallback(string key, string family)
    {
        var typeface = new Typeface(Resource(key));
        Assert.True(FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs));
        Assert.Equal(family, glyphs.FamilyName);
    }

    [AvaloniaFact]
    public void StartMenu_TabHeaders_And_NewGame_UseTitleFont()
    {
        var title = Resource("TitleFont");
        var view = new StartMenuView();
        var window = new Window { Content = view };
        window.Show();
        foreach (var tab in view.GetVisualDescendants().OfType<TabItem>())
            Assert.Equal(title, tab.FontFamily);
        var newGame = view.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "New Game");
        Assert.Equal(title, newGame.FontFamily);
    }

    [AvaloniaFact]
    public void EmbeddedFontLicense_IsOflWithOriginalCopyrightNotices()
    {
        var text = ReadEmbeddedOfl();
        Assert.Contains("Planewalker © (Neale Davidson). 2011. All Rights Reserved", text);
        Assert.Contains("Planewalker Dings © (Neale Davidson). 2011-2014. All Rights Reserved", text);
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", text);
        Assert.Contains("licensed separately from the Eternities Map project (GPLv3)", text);
    }

    [AvaloniaFact]
    public void EmbeddedFontLicense_IsTheFullCanonicalOflText()
    {
        var text = ReadEmbeddedOfl();
        Assert.Equal(ExpectedOflSha256, Sha256(text));

        var start = text.IndexOf("SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007", StringComparison.Ordinal);
        Assert.True(start >= 0, "OFL version heading is missing");
        Assert.Equal(ExpectedCanonicalOflSha256, Sha256(text[start..]));

        // Required OFL 1.1 sections, all five conditions, termination and disclaimer.
        foreach (var required in new[]
                 {
                     "PREAMBLE", "DEFINITIONS", "PERMISSION & CONDITIONS", "TERMINATION", "DISCLAIMER",
                     "\"Font Software\" refers", "\"Reserved Font Name\" refers",
                     "1) Neither the Font Software nor any of its individual components",
                     "2) Original or Modified Versions of the Font Software may be bundled",
                     "3) No Modified Version of the Font Software may use the Reserved Font Name(s)",
                     "4) The name(s) of the Copyright Holder(s) or the Author(s)",
                     "5) The Font Software, modified or unmodified, in part or in whole, must be distributed",
                     "This license becomes null and void if any of the above conditions are not met.",
                     "THE FONT SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND",
                     "IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER",
                 })
            Assert.Contains(required, text);
    }

    [AvaloniaFact]
    public void EmbeddedFontLicense_MatchesTheRepositoryFile()
    {
        var text = ReadEmbeddedOfl();
        var root = FindRepoRoot();
        var file = Path.Combine(root, "src", "EternitiesMap.App", "Assets", "Fonts", "OFL.txt");
        var disk = File.ReadAllText(file).Replace("\r\n", "\n");
        Assert.Equal(disk, text);
        // Desktop publishes this same file as OFL.txt next to the app (see EternitiesMap.Desktop.csproj).
        var desktop = File.ReadAllText(Path.Combine(root, "src", "EternitiesMap.Desktop", "EternitiesMap.Desktop.csproj"));
        Assert.Contains("../EternitiesMap.App/Assets/Fonts/OFL.txt", desktop);
        Assert.Contains("Link=\"OFL.txt\"", desktop);
        Assert.Contains("CopyToPublishDirectory=\"PreserveNewest\"", desktop);
    }

    private static string ReadEmbeddedOfl()
    {
        using var stream = AssetLoader.Open(new Uri("avares://EternitiesMap.App/Assets/Fonts/OFL.txt"));
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    private static string Sha256(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "EternitiesMap2.sln"))) return dir.FullName;
        throw new InvalidOperationException("Repository root (EternitiesMap2.sln) not found above " + AppContext.BaseDirectory);
    }
}
