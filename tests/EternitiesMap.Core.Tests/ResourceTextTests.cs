using EternitiesMap.Core.Tests.TestSupport;

namespace EternitiesMap.Core.Tests;

public class ResourceTextTests
{
    [Fact]
    public void RefusalReasonsComeFromResources() =>
        Assert.Equal("Nothing to undo", CoreStrings.Undo_Nothing);
}
