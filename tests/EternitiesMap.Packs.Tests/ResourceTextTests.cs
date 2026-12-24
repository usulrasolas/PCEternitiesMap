namespace EternitiesMap.Packs.Tests;

public class ResourceTextTests
{
    /// <summary>The Scryfall download runs on a background thread; its messages must be readable there too.</summary>
    [Fact]
    public async Task MessagesAreReadableOnABackgroundThread() =>
        Assert.Equal("Scryfall couldn't be reached",
            await Task.Run(() => PackStrings.Scryfall_Unreachable));

}
