using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class BeltsTests
{
    private const double PolarEquator = 50000;
    private const double Centre = 512000;

    private static double Latitude(double z) => Math.Clamp((Centre - z) / PolarEquator, -1, 1);

    private static readonly Lazy<Belts> Vanilla = new(() =>
    {
        var globe = new Globe(Latitude, Fixtures.BlockMetres);
        var zonal = new ZonalClimate(Fixtures.Config().Belts, globe, (_, z, _) => 40 - 60 * Math.Abs(Latitude(z)), 24, 1024000, Centre, PolarEquator);
        return new Belts(Fixtures.Config().Belts, Fixtures.Config().Lows, new BoundaryLayer(Fixtures.Config().Lows, Fixtures.Config().Air.BoundaryLayerMetres), zonal, 24, 1.225);
    });

    [Fact]
    public void BlowsTheTradesFromTheEastInTheTropics()
    {
        Assert.InRange(Vanilla.Value.SurfaceMps(12, 0), -Fixtures.Config().Lows.Names[0].MinMps, -3);
    }

    [Fact]
    public void ShearsTheAirLeastAtTheEquatorsEdgeOfTheTrades()
    {
        var belts = Vanilla.Value;
        Assert.True(belts.ShearMps(7, 0) < belts.ShearMps(15, 0));
        Assert.True(belts.ShearMps(7, 0) < belts.ShearMps(45, 0));
    }

    [Fact]
    public void BlowsTheWesterliesInMidlatitudes()
    {
        Assert.InRange(Vanilla.Value.SurfaceMps(50, 0), 4, 12);
    }

    [Fact]
    public void RaisesTheSubtropicalHighAboveTheEquatorAndTheStormTrack()
    {
        var belts = Vanilla.Value;
        var high = Enumerable.Range(0, 91).MaxBy(degrees => belts.Pascals(degrees, 0));
        Assert.InRange(high, 18, 35);
        Assert.InRange(belts.Pascals(high, 0) - belts.Pascals(0, 0), 300, 2500);
    }

    [Fact]
    public void SpinsThePlanetNeitherUpNorDown()
    {
        var belts = Vanilla.Value;
        var torque = Enumerable.Range(0, 901).Sum(step =>
        {
            var degrees = step / 10.0;
            var wind = belts.SurfaceMps(degrees, 0);
            var cos = Math.Cos(degrees * Math.PI / 180);
            return Math.Abs(wind) * wind * cos * cos;
        });
        Assert.InRange(torque / 901, -0.5, 0.5);
    }
}
