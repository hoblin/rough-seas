using RoughSeas.Tests.SeaAndWeather;

namespace RoughSeas.Tests.Climate;

public class WorldOceanMapTests
{
    [Fact]
    public void SamplesAPixelOfTheUnbuiltWorldAsItsRegionHoldsIt()
    {
        var sampled = Fixtures.Ocean(7, "0.6");
        var regions = Fixtures.Ocean(7, "0.6");
        var pixels = Enumerable.Range(0, 200).Select(i => (X: 15000 + i * 37 % 400, Z: 16000 + i * 53 % 400)).ToArray();
        Assert.Equal(pixels.Select(pixel => regions.At(pixel.X, pixel.Z)), pixels.Select(pixel => sampled.Sample(pixel.X, pixel.Z)));
    }
}
