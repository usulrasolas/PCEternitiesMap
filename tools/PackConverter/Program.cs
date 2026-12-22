using EternitiesMap.PackConverter;

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: PackConverter <dataFile> <legacyRoot (the 1.x EternitiesMap folder)> <outputPacksRoot>");
    return 2;
}

try
{
    var report = Converter.Run(args[0], args[1], args[2]);
    Console.WriteLine($"{report.Cards} cards, {report.Packs} packs, {report.Problems.Count} problems");
    foreach (var problem in report.Problems) Console.Error.WriteLine("PROBLEM: " + problem);
    return report.Problems.Count == 0 ? 0 : 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine("ERROR: " + ex.Message);
    return 1;
}
