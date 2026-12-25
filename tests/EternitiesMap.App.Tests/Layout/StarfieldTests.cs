using EternitiesMap.App.Layout;

namespace EternitiesMap.App.Tests.Layout;

public class StarfieldTests
{
    [Fact]
    public void Create_LayersMatchTheDesign()
    {
        var layers = Starfield.Create(new Random(1)).Layers;
        Assert.Equal(
            [(701, 90, 0.10, 0.6, false), (853, 35, 0.20, 0.9, false), (997, 9, 0.35, 1.3, true)],
            layers.Select(l => (l.Tile, l.Stars.Count, l.Depth, l.Radius, l.Halo)));
    }

    [Fact]
    public void Create_StarsStayClearOfTheTileEdge_WithTheirLayersAlphaAndHue()
    {
        (int Min, int Max)[] alpha = [(70, 130), (130, 190), (190, 250)];
        for (var seed = 0; seed < 20; seed++)
        {
            var layers = Starfield.Create(new Random(seed)).Layers;
            for (var i = 0; i < layers.Count; i++)
                Assert.All(layers[i].Stars, star =>
                {
                    Assert.InRange(star.X, 6, layers[i].Tile - 6);
                    Assert.InRange(star.Y, 6, layers[i].Tile - 6);
                    Assert.InRange(star.Alpha, alpha[i].Min, alpha[i].Max);
                    Assert.InRange(star.Hue, 210, 250);
                });
        }
    }

    [Fact]
    public void Create_SameSeedSameSky_OtherSeedOtherSky()
    {
        static IEnumerable<Star> Stars(int seed) => Starfield.Create(new Random(seed)).Layers.SelectMany(l => l.Stars);
        Assert.Equal(Stars(5), Stars(5));
        Assert.NotEqual(Stars(5), Stars(6));
    }

    [Fact]
    public void Create_TileSizesArePairwiseCoprime()
    {
        static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
        var tiles = Starfield.Create(new Random(1)).Layers.Select(l => l.Tile).ToList();
        for (var i = 0; i < tiles.Count; i++)
            for (var j = i + 1; j < tiles.Count; j++)
                Assert.Equal(1, Gcd(tiles[i], tiles[j]));
    }

    [Theory, InlineData(100, 0.35, 35), InlineData(-104, 0.10, -10), InlineData(7, 0.10, 1), InlineData(0, 0.20, 0)]
    public void Offset_IsAWholePixelFractionOfTheShift(double shift, double depth, double expected) =>
        Assert.Equal(expected, Starfield.Offset(shift, depth));

    [Theory, InlineData(701), InlineData(853), InlineData(997)]
    public void Wrap_StaysWithinOneTileLeftOfZero_AndMovesByWholeTiles(int tile)
    {
        for (var offset = -5000; offset <= 5000; offset++)
        {
            var wrapped = Starfield.Wrap(offset, tile);
            Assert.True(wrapped >= -tile && wrapped < 0, $"{offset} wrapped to {wrapped}");
            Assert.Equal(0, Math.Abs(offset - wrapped) % tile);
        }
    }
}
