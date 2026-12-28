using Newtonsoft.Json;
using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class PressureFieldTests
{
    private static BoundaryLayer Layer(LowsConfig config) => new(config, Fixtures.Config().Air.BoundaryLayerMetres);

    private const double PascalsPerBlockNorth = 0.2;

    private sealed class Calm : ISurroundings
    {
        public Around At(double x, double z, double hours) => new(0, 0, 10, 1, 10);

        public void Forget() { }
    }

    private static PressureField Field(double latitude, double seaShare)
    {
        var config = JsonConvert.DeserializeObject<LowsConfig>(JsonConvert.SerializeObject(Fixtures.Config().Lows))!;
        config.SeedsPerMillionKm2PerDay = 0;
        var globe = new Globe(z => latitude - z * 1e-9, Fixtures.BlockMetres);
        var lows = new Lows(config, 1234, globe, new Calm(), (_, _, _) => (0, 0), (_, _) => seaShare, (_, _, _) => 0, (_, _, _) => 0, Layer(config), 1.225);
        return new PressureField(config, Layer(config), globe, lows, (_, z, _) => -PascalsPerBlockNorth * z, (_, _) => seaShare, 1.225);
    }

    private static double TowardDegrees(PressureWind wind) => Compass.TowardDegrees(wind.X, wind.Z);

    [Fact]
    public void BlowsWithTheLowOnItsLeftAcrossTheIsobarsAtSea()
    {
        var wind = Field(latitude: 0.5, seaShare: 1).At(0, 0, 0);
        Assert.Equal(5.54, wind.Speed, 1);
        Assert.InRange(TowardDegrees(wind), 255, 270);
    }

    [Fact]
    public void BlowsWeakerAndFurtherAcrossTheIsobarsOverLand()
    {
        var land = Field(latitude: 0.5, seaShare: 0).At(0, 0, 0);
        var sea = Field(latitude: 0.5, seaShare: 1).At(0, 0, 0);
        Assert.True(land.Speed < sea.Speed);
        Assert.True(TowardDegrees(land) < TowardDegrees(sea));
    }

    [Fact]
    public void BlowsStraightTowardTheLowAtTheEquator()
    {
        var wind = Field(latitude: 0, seaShare: 1).At(0, 0, 0);
        Assert.Equal(180, TowardDegrees(wind), 0);
    }
}
