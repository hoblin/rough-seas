using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class AirMassTests
{
    private const int CellBlocks = 512;
    private const double Now = 1000;
    private const double Coast = 0;

    private class SeaWestOfCoast(double sea, double land, double usualLand, double wetness = 1) : IAirSurface
    {
        public Surface At(double x, double z, double hours) => x < Coast ? new Surface(sea, 1, 1) : new Surface(land, wetness, 0);

        public double UsualCelsius(double x, double z, double hours) => x < Coast ? sea : usualLand;
    }

    private class OpenWater(double water, double usualAir) : IAirSurface
    {
        public Surface At(double x, double z, double hours) => new(water, 1, 1);

        public double UsualCelsius(double x, double z, double hours) => usualAir;
    }

    private static AirMass Air(IAirSurface surface, double eastMps, double risingMps = 0) =>
        new(Fixtures.Config().Air, surface, surface, new Globe(_ => 0.5, Fixtures.BlockMetres), CellBlocks, (_, _, _) => (eastMps, 0), Fixtures.Config().Lows.Surface.Ratio, (_, _, _) => risingMps, (_, _, _) => risingMps);

    [Fact]
    public void BringsTheSeasMildnessOntoTheCoastWithAnOnshoreWind()
    {
        var air = Air(new SeaWestOfCoast(sea: 8, land: -20, usualLand: -20), eastMps: 10);
        Assert.InRange(air.At(5 * CellBlocks, 0, Now).WarmthCelsius, 15, 28);
    }

    [Fact]
    public void LeavesTheCoastItsOwnColdWithAnOffshoreWind()
    {
        var air = Air(new SeaWestOfCoast(sea: 8, land: -20, usualLand: -20), eastMps: -10);
        Assert.Equal(0, air.At(5 * CellBlocks, 0, Now).WarmthCelsius, 1);
    }

    [Fact]
    public void KeepsHalfTheSeasMildnessThreeThousandKilometresInland()
    {
        var air = Air(new SeaWestOfCoast(sea: 8, land: -20, usualLand: -20), eastMps: 10);
        Assert.InRange(air.At(30 * CellBlocks, 0, Now).WarmthCelsius, 11, 15);
    }

    [Fact]
    public void LosesTheSeasMildnessDeepInAContinent()
    {
        var air = Air(new SeaWestOfCoast(sea: 8, land: -20, usualLand: -20), eastMps: 10);
        Assert.Equal(0, air.At(100 * CellBlocks, 0, Now).WarmthCelsius, 1);
    }

    [Fact]
    public void WarmsTheAirOverOpenWaterInAPolarWinter()
    {
        var air = Air(new OpenWater(water: -1.8, usualAir: -25), eastMps: 10);
        Assert.InRange(air.At(0, 0, Now).WarmthCelsius, 20, 23.2);
    }

    [Fact]
    public void TakesUpMoistureOverTheSeaAsFastAsItsTopDriesIt()
    {
        var air = Air(new OpenWater(water: 20, usualAir: 20), eastMps: 10);
        Assert.Equal(0.0105, air.At(0, 0, Now).Humidity, 4);
    }

    [Theory]
    [InlineData(7, 0.725)]
    [InlineData(4, 0.602)]
    public void SettlesSeaAirDrierInAWeakerWind(double mps, double share)
    {
        Assert.Equal(share, Fixtures.Config().Air.SettledHumidityShare(mps), 3);
    }

    [Fact]
    public void DriesOutOverADesert()
    {
        var air = Air(new SeaWestOfCoast(sea: 20, land: 20, usualLand: 20, wetness: 0), eastMps: 10);
        Assert.InRange(air.At(100 * CellBlocks, 0, Now).Humidity, 0, 0.001);
    }

    [Fact]
    public void RainsWhereMoistAirRises()
    {
        var air = Air(new OpenWater(water: 20, usualAir: 20), eastMps: 10, risingMps: 0.01);
        Assert.InRange(air.RainMmPerHour(0, 0, Now), 0.2, 0.6);
    }

    [Fact]
    public void RainsNothingWhereTheAirSinks()
    {
        var air = Air(new OpenWater(water: 20, usualAir: 20), eastMps: 10, risingMps: -0.01);
        Assert.Equal(0, air.RainMmPerHour(0, 0, Now));
    }
}
