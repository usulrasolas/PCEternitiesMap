using EternitiesMap.App.Presentation;

namespace EternitiesMap.App.Tests.Presentation;

public class ErrorCardsTests
{
    [Fact]
    public void All_TwelveCards_UniqueIds_TextPresent()
    {
        Assert.Equal(12, ErrorCards.All.Count);
        Assert.Equal(12, ErrorCards.All.Select(c => c.Id).Distinct().Count());
        Assert.All(ErrorCards.All, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Name));
            Assert.False(string.IsNullOrWhiteSpace(c.TypeLine));
            Assert.False(string.IsNullOrWhiteSpace(c.Text));
            Assert.False(string.IsNullOrWhiteSpace(c.Meaning));
        });
    }

    [Theory]
    [InlineData(ErrorCards.NoPlanes, "An Empty World")]
    [InlineData(ErrorCards.Unhandled, "Something Has Gone Wrong")]
    [InlineData(ErrorCards.CriticalLogic, "The End of Everything")]
    [InlineData(ErrorCards.ExpectedException, "Hang On, This Could Get Rough")]
    public void Get_ByNamedId(string id, string name) => Assert.Equal(name, ErrorCards.Get(id).Name);

    [Fact]
    public void Get_Unknown_Throws() => Assert.Throws<ArgumentException>(() => ErrorCards.Get("nope"));
}
