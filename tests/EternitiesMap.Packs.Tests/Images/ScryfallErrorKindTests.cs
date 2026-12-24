using EternitiesMap.Packs.Images;

namespace EternitiesMap.Packs.Tests.Images;

/// <summary>The downloader classifies failures by kind and status, never by the message text (which is translated).</summary>
public class ScryfallErrorKindTests
{
    [Theory]
    [InlineData(ScryfallErrorKind.Unreachable, null, true)]
    [InlineData(ScryfallErrorKind.HttpStatus, 503, true)]
    [InlineData(ScryfallErrorKind.HttpStatus, 404, false)]
    [InlineData(ScryfallErrorKind.NoImage, null, false)]
    public void ServerTroubleIsUnreachable(ScryfallErrorKind kind, int? status, bool expected) =>
        Assert.Equal(expected, ScryfallDownloader.IsUnreachable(kind, status));
}
