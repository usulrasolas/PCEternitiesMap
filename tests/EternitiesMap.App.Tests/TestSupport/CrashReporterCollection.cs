namespace EternitiesMap.App.Tests.TestSupport;

/// <summary>
/// Test classes that set or depend on the static <c>CrashReporter.Current</c> share this collection, so they never
/// run at the same time as each other.
/// </summary>
[CollectionDefinition(Name)]
public sealed class CrashReporterCollection
{
    public const string Name = "CrashReporter.Current";
}
