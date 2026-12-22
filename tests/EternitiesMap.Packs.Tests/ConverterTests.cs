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

    private static JsonObject Card(JsonObject root, int number) =>
        root["cards"]!.AsArray().Single(c => c!.AsObject()["n"]!.GetValue<int>() == number)!.AsObject();

    private static JsonObject Pack(JsonObject root, string id) =>
        root["packs"]!.AsArray().Single(p => p!.AsObject()["id"]!.GetValue<string>() == id)!.AsObject();

    [Fact]
    public void Converter_InvalidPackMetadata_IsRejectedWithoutOutput()
    {
        var mutations = new (Action<JsonObject> Mutate, string Expected)[]
        {
            (root => Pack(root, "pca")["defaultEnabled"] = false, "Pack pca: defaultEnabled must be true"),
            (root => Pack(root, "moc")["defaultEnabled"] = false, "Pack moc: defaultEnabled must be true"),
            (root => Pack(root, "amonkhet-me")["defaultEnabled"] = true, "Pack amonkhet-me: defaultEnabled must be false"),
            (root => Pack(root, "pca")["name"] = "   ", "Pack pca: missing name"),
            (root => Pack(root, "pca")["description"] = "", "Pack pca: missing description"),
            (root => Pack(root, "pca").Remove("description"), "Pack pca: missing description"),
            (root => Pack(root, "pca")["defaultEnabled"] = "yes", "Pack pca: defaultEnabled must be true or false"),
        };
        foreach (var (mutate, expected) in mutations)
        {
            var work = NewTemp();
            var data = WriteMutatedData(work, mutate);
            var output = Path.Combine(work, "out");
            var report = Converter.Run(data, FakeLegacyRoot(), output);
            Assert.Contains(report.Problems, p => p.Contains(expected, StringComparison.Ordinal));
            Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
        }
    }

    [Fact]
    public void Converter_InvalidSettingDeclarations_AreRejectedWithoutOutput()
    {
        static JsonObject Setting(JsonObject root, int index) =>
            Pack(root, "pca")["settings"]!.AsArray()[index]!.AsObject();

        var mutations = new (Action<JsonObject> Mutate, string Expected)[]
        {
            (root => Setting(root, 0)["type"] = "text", "type must be bool or int"),
            (root => Setting(root, 0)["default"] = "10", "default must be a whole number"),
            (root => Setting(root, 0)["default"] = JsonValue.Create(1.5), "default must be a whole number"),
            (root => Setting(root, 0)["default"] = 0, "default must be within min and max"),
            (root => Setting(root, 0)["min"] = 100, "min must not be greater than max"),
            (root => Setting(root, 0)["min"] = "1", "min must be a whole number"),
            (root => Setting(root, 0).Remove("default"), "missing default"),
            (root => Setting(root, 0)["id"] = "bad id", "start with a letter"),
            (root => Setting(root, 1)["default"] = "true", "default must be true or false"),
            (root => Setting(root, 1)["min"] = 1, "bool setting must not declare min or max"),
            (root => Setting(root, 1).Remove("label"), "missing label"),
        };
        foreach (var (mutate, expected) in mutations)
        {
            var work = NewTemp();
            var data = WriteMutatedData(work, mutate);
            var output = Path.Combine(work, "out");
            var report = Converter.Run(data, FakeLegacyRoot(), output);
            Assert.Contains(report.Problems, p => p.Contains(expected, StringComparison.Ordinal));
            Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
        }
    }

    [Fact]
    public void Converter_InvalidOptionDeclarations_AreRejectedWithoutOutput()
    {
        var mutations = new (Action<JsonObject> Mutate, string Expected)[]
        {
            (root => Pack(root, "pc2019")["options"]!.AsArray()[0]!.AsObject()["default"] = "false", "default must be true or false"),
            (root => Pack(root, "pc2019")["options"]!.AsArray()[0]!.AsObject()["label"] = " ", "missing label"),
            (root => Pack(root, "pc2019")["options"]!.AsArray()[0]!.AsObject().Remove("default"), "default must be true or false"),
            (root => Pack(root, "pc2019")["options"]!.AsArray().Add(Pack(root, "pc2019")["options"]!.AsArray()[0]!.DeepClone()), "duplicate id"),
            (root => Pack(root, "pc2019")["options"]!.AsArray()[0]!.AsObject()["parent"] = "missing", "unknown parent"),
        };
        foreach (var (mutate, expected) in mutations)
        {
            var work = NewTemp();
            var data = WriteMutatedData(work, mutate);
            var output = Path.Combine(work, "out");
            var report = Converter.Run(data, FakeLegacyRoot(), output);
            Assert.Contains(report.Problems, p => p.Contains(expected, StringComparison.Ordinal));
            Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
        }
    }

    [Fact]
    public void Converter_UnsupportedStatus_IsExactReviewedSet_AndChangedDataIsRejected()
    {
        var mutations = new (Action<JsonObject> Mutate, string Expected)[]
        {
            (root => Card(root, 1)["status"] = "broken", "unknown status"),
            (root => Card(root, 149)["name"] = "Renamed Prison", "reviewed unsupported card must be"),
            (root => Card(root, 149)["id"] = "renamed-prison", "reviewed unsupported card must be"),
            (root => Card(root, 149)["status"] = null, "reviewed unsupported card must have status"),
            (root => Card(root, 150)["status"] = "unsupported", "unexpected unsupported card"),
            (root => Card(root, 1)["status"] = 5, "status must be null or \"unsupported\""),
            (root => Card(root, 267)["pack"] = "pc2019", "reviewed unsupported card must be"),
        };
        foreach (var (mutate, expected) in mutations)
        {
            var work = NewTemp();
            var data = WriteMutatedData(work, mutate);
            var output = Path.Combine(work, "out");
            var report = Converter.Run(data, FakeLegacyRoot(), output);
            Assert.Contains(report.Problems, p => p.Contains(expected, StringComparison.Ordinal));
            Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
        }
    }

    [Fact]
    public void Converter_SourcePathWithColonOrAds_IsRejectedWithoutOutput()
    {
        var work = NewTemp();
        var data = WriteMutatedData(work, root => Card(root, 1)["source"] = "Resources/cards/c1.jpg:stream");
        var output = Path.Combine(work, "out");
        var report = Converter.Run(data, FakeLegacyRoot(), output);
        Assert.Contains(report.Problems, p => p.Contains("Card 1", StringComparison.Ordinal)
            && p.Contains("unsafe source path", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_SymlinkSourceImage_IsRejectedWithoutOutput()
    {
        var legacy = FakeLegacyRoot();
        using var doc = JsonDocument.Parse(File.ReadAllText(RepoPaths.DataFile));
        var sources = doc.RootElement.GetProperty("cards").EnumerateArray()
            .Take(2).Select(c => Path.Combine(legacy, c.GetProperty("source").GetString()!.Replace('/', Path.DirectorySeparatorChar))).ToList();
        File.Delete(sources[0]);
        try { File.CreateSymbolicLink(sources[0], sources[1]); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return; }
        var work = NewTemp();
        var output = Path.Combine(work, "out");
        var report = Converter.Run(RepoPaths.DataFile, legacy, output);
        Assert.Contains(report.Problems, p => p.Contains("Card 1", StringComparison.Ordinal)
            && p.Contains("link", StringComparison.Ordinal));
        Assert.False(Directory.Exists(output), "converter must not write output when validation fails");
    }

    [Fact]
    public void Converter_CleansStaleOutput_AndLeavesSiblingOutsideOutputUntouched()
    {
        var legacy = FakeLegacyRoot();
        var output = NewTemp();
        Directory.CreateDirectory(Path.Combine(output, "pca", "images"));
        File.WriteAllText(Path.Combine(output, "pca", "images", "stale.jpg"), "stale");
        File.WriteAllText(Path.Combine(output, "pca", "extra.txt"), "stale");
        File.WriteAllText(Path.Combine(output, "pca", "pack.json"), "stale");
        Directory.CreateDirectory(Path.Combine(output, "stale-pack"));
        File.WriteAllText(Path.Combine(output, "stale-pack", "pack.json"), "{}");
        File.WriteAllText(Path.Combine(output, "stale-pack", "old.jpg"), "old");
        File.WriteAllText(Path.Combine(output, "loose.txt"), "stale");
        var sibling = NewTemp();
        Directory.CreateDirectory(sibling);
        var siblingPack = Path.Combine(sibling, "pack.json");
        File.WriteAllText(siblingPack, "{}");

        var report = Converter.Run(RepoPaths.DataFile, legacy, output);

        Assert.Empty(report.Problems);
        Assert.False(File.Exists(Path.Combine(output, "pca", "images", "stale.jpg")));
        Assert.False(File.Exists(Path.Combine(output, "pca", "extra.txt")));
        Assert.False(Directory.Exists(Path.Combine(output, "stale-pack")));
        Assert.False(File.Exists(Path.Combine(output, "loose.txt")));
        Assert.Equal(14, Directory.GetDirectories(output).Length);
        Assert.Equal("{}", File.ReadAllText(siblingPack));
        var parent = Path.GetDirectoryName(output)!;
        var leaf = Path.GetFileName(output);
        Assert.Empty(Directory.GetDirectories(parent, "." + leaf + ".*"));
    }

    [Fact]
    public void Converter_ValidationFailure_DoesNotTouchExistingOutput()
    {
        var legacy = FakeLegacyRoot();
        var output = NewTemp();
        Directory.CreateDirectory(output);
        var marker = Path.Combine(output, "keep.txt");
        File.WriteAllText(marker, "keep");
        var work = NewTemp();
        var data = WriteMutatedData(work, root => Card(root, 1)["status"] = "broken");
        var report = Converter.Run(data, legacy, output);
        Assert.NotEmpty(report.Problems);
        Assert.Equal("keep", File.ReadAllText(marker));
        Assert.Empty(Directory.GetDirectories(output));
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
