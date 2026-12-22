using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    private static string WriteMutatedData(string directory, Action<JsonObject> mutate)
    {
        Directory.CreateDirectory(directory);
        var root = JsonNode.Parse(File.ReadAllText(RepoPaths.DataFile))!.AsObject();
        mutate(root);
        var data = Path.Combine(directory, "data.json");
        File.WriteAllText(data, root.ToJsonString());
        return data;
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
    public void Converter_CopiesSourceImageBytes()
    {
        var legacy = FakeLegacyRoot();
        var output = NewTemp();
        Assert.Empty(Converter.Run(RepoPaths.DataFile, legacy, output).Problems);

        using var doc = JsonDocument.Parse(File.ReadAllText(RepoPaths.DataFile));
        var checkedCards = 0;
        foreach (var card in doc.RootElement.GetProperty("cards").EnumerateArray())
        {
            var packId = card.GetProperty("pack").GetString()!;
            var id = card.GetProperty("id").GetString()!;
            var source = card.GetProperty("source").GetString()!;
            var sourcePath = Path.Combine(legacy, source.Replace('/', Path.DirectorySeparatorChar));
            var generated = Path.Combine(output, packId, "images", id + Path.GetExtension(source).ToLowerInvariant());

            Assert.True(File.Exists(generated), $"{packId}/{id} image not generated");
            Assert.True(File.ReadAllBytes(sourcePath).AsSpan().SequenceEqual(File.ReadAllBytes(generated)),
                $"{packId}/{id} image bytes differ from source");
            checkedCards++;
        }
        Assert.Equal(278, checkedCards);
    }

    [Fact]
    public void CommittedPackImages_MatchReviewedHashes()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(RepoPaths.ImageHashesFile));
        var expected = doc.RootElement.EnumerateObject()
            .ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
        var committed = Directory.GetFiles(RepoPaths.BuiltInPacks, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(RepoPaths.BuiltInPacks, f).Replace('\\', '/'))
            .Where(f => !f.EndsWith("/pack.json", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected.Keys.Order(StringComparer.Ordinal), committed);
        foreach (var relative in committed)
        {
            var actual = Hash(Path.Combine(RepoPaths.BuiltInPacks, relative)).ToLowerInvariant();
            Assert.Equal(expected[relative], actual);
        }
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
        // Fake image bytes can differ from the committed ones; the relative file set must match exactly.
        Assert.Equal(Relative(RepoPaths.BuiltInPacks), Relative(output));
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
        var output = Path.Combine(work, "out");

        var report = Converter.Run(data, emptyLegacy, output);

        Assert.Contains(report.Problems, p => p.Contains("c1.jpg", StringComparison.Ordinal));
        Assert.NotEmpty(report.Problems);
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_UnsafeSourcePath_IsReportedWithoutOutput()
    {
        var work = NewTemp();
        var data = WriteMutatedData(work, root => root["cards"]!.AsArray()[0]!.AsObject()["source"] = "../outside.jpg");
        var output = Path.Combine(work, "out");

        var report = Converter.Run(data, FakeLegacyRoot(), output);

        Assert.Contains(report.Problems, p => p.Contains("Card 1", StringComparison.Ordinal)
            && p.Contains("unsafe source path", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_EmptySource_IsReportedWithoutOutput()
    {
        var work = NewTemp();
        var data = WriteMutatedData(work, root => root["cards"]!.AsArray()[0]!.AsObject()["source"] = "");
        var output = Path.Combine(work, "out");

        var report = Converter.Run(data, FakeLegacyRoot(), output);

        Assert.Contains(report.Problems, p => p.Contains("Card 1", StringComparison.Ordinal)
            && p.Contains("missing source", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_InvalidOptionId_IsReportedWithoutOutput()
    {
        var work = NewTemp();
        var data = WriteMutatedData(work, root =>
        {
            var options = root["packs"]!.AsArray()[0]!.AsObject()["options"]!.AsArray();
            options.Add(new JsonObject { ["id"] = "bad id", ["label"] = "Bad", ["default"] = false });
        });
        var output = Path.Combine(work, "out");

        var report = Converter.Run(data, FakeLegacyRoot(), output);

        Assert.Contains(report.Problems, p => p.Contains("bad id", StringComparison.Ordinal)
            && p.Contains("start with a letter", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_DuplicateSettingId_IsReportedWithoutOutput()
    {
        var work = NewTemp();
        var data = WriteMutatedData(work, root =>
        {
            var settings = root["packs"]!.AsArray()[0]!.AsObject()["settings"]!.AsArray();
            settings.Add(settings[0]!.DeepClone());
        });
        var output = Path.Combine(work, "out");

        var report = Converter.Run(data, FakeLegacyRoot(), output);

        Assert.Contains(report.Problems, p => p.Contains("duplicate id", StringComparison.Ordinal)
            && p.Contains("aretopolisMax", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_InvalidScryfallId_IsReportedWithoutOutput()
    {
        var work = NewTemp();
        var data = WriteMutatedData(work, root => root["cards"]!.AsArray()[0]!.AsObject()["scryfallId"] = "not-a-guid");
        var output = Path.Combine(work, "out");

        var report = Converter.Run(data, FakeLegacyRoot(), output);

        Assert.Contains(report.Problems, p => p.Contains("Card 1", StringComparison.Ordinal)
            && p.Contains("scryfallId", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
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
