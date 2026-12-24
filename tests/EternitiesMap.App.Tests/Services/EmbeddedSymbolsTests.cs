using System.Reflection;
using System.Reflection.PortableExecutable;
using EternitiesMap.App.Services;
using EternitiesMap.Core;
using EternitiesMap.Packs;

namespace EternitiesMap.App.Tests.Services;

/// <summary>
/// The published app ships no loose .pdb files, so a crash report has file names and line numbers only for assemblies
/// that carry their own symbols. EternitiesMap.Desktop is not referenced here: its project file refuses to
/// publish without embedded symbols, and CI also checks a real crash of the published Linux app.
/// </summary>
public class EmbeddedSymbolsTests
{
    public static TheoryData<Type> OneTypePerAssembly => new() { typeof(CrashLog), typeof(Game), typeof(PackCatalog) };

    [Theory]
    [MemberData(nameof(OneTypePerAssembly))]
    public void Assembly_CarriesItsOwnDebugSymbols(Type type)
    {
        Assembly assembly = type.Assembly;
        using var pe = new PEReader(File.OpenRead(assembly.Location));

        Assert.Contains(pe.ReadDebugDirectory(), e => e.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
    }
}
