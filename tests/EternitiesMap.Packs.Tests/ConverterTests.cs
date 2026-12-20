using System.Security.Cryptography;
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

    [Fact]
    public void Converter_AllCardsAccountedFor()
    {
        var output = NewTemp();
        var report = Converter.Run(RepoPaths.DataFile, RepoPaths.LegacyRoot, output);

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
        var a = NewTemp();
        var b = NewTemp();
        Assert.Empty(Converter.Run(RepoPaths.DataFile, RepoPaths.LegacyRoot, a).Problems);
        Assert.Empty(Converter.Run(RepoPaths.DataFile, RepoPaths.LegacyRoot, b).Problems);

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
