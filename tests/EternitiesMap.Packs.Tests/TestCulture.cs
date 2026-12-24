using System.Globalization;
using System.Runtime.CompilerServices;

namespace EternitiesMap.Packs.Tests;

/// <summary>Tests assert English text, whatever language the machine running them uses.</summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void English()
    {
        var english = CultureInfo.GetCultureInfo("en");
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentUICulture = english;
    }
}
