using System.Security.Cryptography;
using System.Text.Json;
using EternitiesMap.PackConverter;
using EternitiesMap.Packs.Tests.TestSupport;

namespace EternitiesMap.Packs.Tests;

public sealed class ConverterTests : IDisposable
{
    private readonly List<string> _temp = [];

    private string NewTemp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "em-converter-" + Guid.NewGuid().ToString("N"));
        _temp.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (var dir in _temp)
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    /// <summary>Small placeholder files for every source image, so the converter tests do not depend on the legacy VB tree.</summary>
    private string FakeLegacyRoot()
    {
        var root = NewTemp();
        using var doc = JsonDocument.Parse(File.ReadAllText(RepoPaths.DataFile));
        foreach (var card in doc.RootElement.GetProperty("cards").EnumerateArray())
        {
            var source = card.GetProperty("source").GetString()!.Replace('/', Path.DirectorySeparatorChar);
            var path = Path.Combine(root, source);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [(byte)(card.GetProperty("n").GetInt32() % 251), 0xAA]);
        }
        return root;
    }

    [Fact]
    public void Converter_AllCardsAccountedFor()
    {
        var output = NewTemp();
        var report = Converter.Run(RepoPaths.DataFile, FakeLegacyRoot(), output);

        Assert.Empty(report.Problems);
        Assert.Equal(278, report.Cards);
        Assert.Equal(14, report.Packs);
        Assert.Equal(14, Directory.GetDirectories(output).Length);
        Assert.Equal(278, Directory.GetFiles(output, "*", SearchOption.AllDirectories)
            .Count(f => !f.EndsWith("pack.json", StringComparison.Ordinal)));
    }

    [Fact]
    public void Converter_IsDeterministic()
    {
        var legacy = FakeLegacyRoot();
        var a = NewTemp();
        var b = NewTemp();
        Assert.Empty(Converter.Run(RepoPaths.DataFile, legacy, a).Problems);
        Assert.Empty(Converter.Run(RepoPaths.DataFile, legacy, b).Problems);

        var filesA = Relative(a);
        Assert.Equal(filesA, Relative(b));
        foreach (var file in filesA)
        {
            var pa = Path.Combine(a, file);
            var pb = Path.Combine(b, file);
            if (file.EndsWith("pack.json", StringComparison.Ordinal))
                Assert.True(File.ReadAllBytes(pa).AsSpan().SequenceEqual(File.ReadAllBytes(pb)), file);
            else
            {
                Assert.Equal(new FileInfo(pa).Length, new FileInfo(pb).Length);
                Assert.Equal(Hash(pa), Hash(pb));
            }
        }
    }

    [Fact]
    public void Converter_MatchesCommittedBuiltInPacks()
    {
        var output = NewTemp();
        Assert.Empty(Converter.Run(RepoPaths.DataFile, FakeLegacyRoot(), output).Problems);
        foreach (var committedDir in Directory.GetDirectories(RepoPaths.BuiltInPacks))
        {
            var id = Path.GetFileName(committedDir);
            var generated = Path.Combine(output, id, "pack.json");
            Assert.True(File.Exists(generated), $"converter did not write {id}/pack.json");
            // Git may check committed JSON out with CRLF on Windows; the converter writes LF.
            Assert.Equal(File.ReadAllText(Path.Combine(committedDir, "pack.json")).Replace("\r\n", "\n"),
                File.ReadAllText(generated));
        }
    }

    [Fact]
    public void Converter_MissingSourceImage_IsReportedAsProblem()
    {
        var work = NewTemp();
        Directory.CreateDirectory(work);
        var data = Path.Combine(work, "data.json");
        File.WriteAllText(data, File.ReadAllText(RepoPaths.DataFile));
        var emptyLegacy = Path.Combine(work, "legacy");
        Directory.CreateDirectory(emptyLegacy);

        var report = Converter.Run(data, emptyLegacy, Path.Combine(work, "out"));

        Assert.Contains(report.Problems, p => p.Contains("c1.jpg", StringComparison.Ordinal));
        Assert.NotEmpty(report.Problems);
    }

    private static string[] Relative(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f)).Order(StringComparer.Ordinal).ToArray();

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
