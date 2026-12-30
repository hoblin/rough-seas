using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class AirMassTests
{
    private const int CellBlocks = 512;
    private const double KmPerCell = CellBlocks * Fixtures.BlockMetres / 1000;
    private const double Now = 1000;
    private const double Coast = 0;
    private const double FreshMps = 10;
    private const double LiftMps = 0.02;

    private const double SeaCelsius = 8, WinterLandCelsius = -20;

    /// <summary>How humid ships find the air over the open sea: about 80 percent, day and night (Dai 2006, J. Climate 19).</summary>
    private const double DriestAtSea = 0.7, MoistestAtSea = 0.9;

    private class SeaWestOfCoast(double seaCelsius, double landCelsius, double wetness) : IAirSurface
    {
        public Surface At(double x, double z, double hours) => new(landCelsius, seaCelsius, wetness, SeaShare: x < Coast ? 1 : 0);

        public double UsualCelsius(double x, double z, double hours) => x < Coast ? seaCelsius : landCelsius;
    }

    private static readonly IAirSurface FrozenLandEastOfTheSea = new SeaWestOfCoast(SeaCelsius, WinterLandCelsius, wetness: 1);

    /// <summary>The air over a country in the dark, without the day's sun: no thermals rise from its ground, whether for the air's own stirring or for its storms.</summary>
    private static AirMass Over(IAirSurface surface, double eastwardMps, double convergeMps = 0, double climbMps = 0)
    {
        var air = Fixtures.Config().Air;
        var polarNight = new Sunshine(Watts: 0, MeanWatts: 0, DarkShare: 1);
        var dark = ConvectionPlace.MuggyAfternoon with { DayKelvin = 0, Sunny = false };
        AirStep Wind(double x, double z, double hours) => new(x, z, hours, eastwardMps, WindZ: 0, Seconds: 0, Under: default, convergeMps, climbMps, GlideMps: 0);
        return new AirMass(air, near: surface, far: surface, new Globe(_ => 0.5, Fixtures.BlockMetres), CellBlocks, wind: Wind, aloft: Wind,
            new OpenSea(air, Fixtures.Config().Lows.Surface.Ratio), new Ground(air, (_, _, _) => 0, (_, _) => polarNight),
            new Sky(air, ConvectionPlace.Overhead, (_, _) => 0), dark.Convection(), ConvectionPlace.Levels);
    }

    private static AirState Inland(double km, double eastwardMps) =>
        Over(FrozenLandEastOfTheSea, eastwardMps).At(Math.Round(km / KmPerCell) * CellBlocks, z: 0, Now);

    private static AirState AtSea(double convergeMps = 0, double climbMps = 0) =>
        Over(FrozenLandEastOfTheSea, FreshMps, convergeMps, climbMps).At(x: Coast - CellBlocks, z: 0, Now);

    [Fact]
    public void BringsTheSeasMildnessInlandWithAWindOffItAndLosesItOnTheWay()
    {
        var (coast, inland, deepInland) = (Inland(km: 500, FreshMps), Inland(km: 3000, FreshMps), Inland(km: 20000, FreshMps));

        Assert.True(coast.WarmthCelsius > inland.WarmthCelsius);
        Assert.True(inland.WarmthCelsius > deepInland.WarmthCelsius);
        Assert.Equal(0, deepInland.WarmthCelsius, tolerance: 1);
    }

    [Fact]
    public void LeavesTheCoastItsOwnColdWithAWindOffTheLand()
    {
        Assert.Equal(0, Inland(km: 500, -FreshMps).WarmthCelsius, tolerance: 1);
    }

    // To be rewritten as a feature test in #430.
    // [Fact]
    // public void KeepsMoreThanAThirdAndLessThanTwoThirdsOfTheSeasMildnessAsFarInlandAsMoscow()
    // {
    //     const double kmFromTheAtlantic = 3000;
    //     var kept = Inland(kmFromTheAtlantic, FreshMps).WarmthCelsius / (SeaCelsius - WinterLandCelsius);
    // 
    //     Assert.InRange(kept, 1.0 / 3, 2.0 / 3);
    // }

    // To be rewritten as a feature test in #430.
    // [Fact]
    // public void SettlesOverTheSeaAsHumidAsShipsFindIt()
    // {
    //     const double fairWeatherSinkingMps = 0.002;
    //     var air = AtSea(convergeMps: -fairWeatherSinkingMps);
    // 
    //     Assert.InRange(air.Humidity / Moisture.Saturation(air.WarmCelsius, Fixtures.Config().Air.SurfacePascals), DriestAtSea, MoistestAtSea);
    // }

    [Fact]
    public void DriesOutOverADesert()
    {
        const double oneGram = 0.001;
        var desert = new SeaWestOfCoast(seaCelsius: 20, landCelsius: 20, wetness: 0);

        Assert.True(Over(desert, FreshMps).At(200 * CellBlocks, z: 0, Now).Humidity < oneGram);
    }

    // To be rewritten as a feature test in #430.
    // [Fact]
    // public void RainsItsWaterOutAsItClimbsASlope()
    // {
    //     var (climbed, flat) = (AtSea(climbMps: LiftMps), AtSea());
    // 
    //     Assert.True(climbed.RainedKgPerSquareMetre > flat.RainedKgPerSquareMetre);
    //     Assert.True(climbed.Humidity < flat.Humidity);
    // }

    // To be rewritten as a feature test in #430.
    // [Fact]
    // public void GrowsDrierWhereWindsPartAndTheAirAboveSinksIntoIt()
    // {
    //     Assert.True(AtSea(convergeMps: -LiftMps).Humidity < AtSea().Humidity);
    // }

    [Fact]
    public void LosesNoWaterAsItRunsDownASlope()
    {
        const double nearlyAll = 0.98;

        Assert.True(AtSea(climbMps: -LiftMps).Humidity >= nearlyAll * AtSea().Humidity);
    }

    [Fact]
    public void FeedsStormsOnItsWayOverAWarmSeaWhoseRainWarmsTheColdColumnItBrought()
    {
        const double coldLand = 5, warmSea = 24, aloft = 5000;
        var coldAirOverWarmWater = new SeaWestOfCoast(warmSea, coldLand, wetness: 0.5);
        AirState OffTheLand(double cells) => Over(coldAirOverWarmWater, -FreshMps).At(x: Coast - cells * CellBlocks, z: 0, Now);
        var (ashore, atSea) = (OffTheLand(cells: -4), OffTheLand(cells: 8));

        Assert.True(atSea.RainedKgPerSquareMetre > ashore.RainedKgPerSquareMetre);
        Assert.True(atSea.Upper(ConvectionPlace.Levels).CelsiusAt(aloft) > ashore.Upper(ConvectionPlace.Levels).CelsiusAt(aloft));
    }
}
