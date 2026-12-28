using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectionTests
{
    private static readonly ConvectionPlace ColdAirOverWarmSea = new(ColumnCelsius: 2, Humidity: 0.004, SeaShare: 1, WaterCelsius: 10);

    private static double Rebuild(ConvectionPlace place) => place.Convection().At(0, 0, 0).RebuildKelvinPerHour;

    [Fact]
    public void KicksAParcelByAKelvinWhereTheAirRisesACentimetreASecondFasterThanTheThreshold()
    {
        Assert.Equal(1, Config.Trigger.Kelvin(0.03, 2000), 2);
    }

    [Fact]
    public void GivesAParcelNoKickWhereTheAirSinks()
    {
        Assert.Equal(0, Config.Trigger.Kelvin(-0.02, 1000));
    }

    [Fact]
    public void RebuildsNoFuelUnderAHighsSinkingAirAtNight()
    {
        Assert.True(Rebuild(MuggyAfternoon with { Daytime = hours => 2 - 0.5 * hours, LiftMps = -0.02 }) < 0);
    }

    [Fact]
    public void WarmsTheColumnUnderAHighAsItsAirSinks()
    {
        Assert.Equal(-0.2355, Rebuild(MuggyAfternoon with { LiftMps = -0.02 }) - Rebuild(MuggyAfternoon), 3);
    }

    [Fact]
    public void RebuildsFuelFasterAsTheDayHeatsTheLand()
    {
        Assert.True(Rebuild(MuggyAfternoon) > Rebuild(MuggyAfternoon with { Daytime = hours => 5 - 0.5 * hours }));
    }

    [Fact]
    public void RebuildsFuelFromTheMoistureTheAirTookUpOnItsWaySpreadOverTheCloud()
    {
        Assert.Equal(0.2986, Rebuild(MuggyAfternoon with { MoisteningPerBlock = 1e-5 }) - Rebuild(MuggyAfternoon), 3);
    }

    [Fact]
    public void LosesNoFuelToTheVapourTheRisingAirRainedOutOnItsWay()
    {
        Assert.Equal(Rebuild(MuggyAfternoon), Rebuild(MuggyAfternoon with { RainingOutMps = 0.01, MoisteningPerBlock = -7e-6 }), 6);
    }

    [Fact]
    public void RebuildsFuelInColdAirAsAWarmSeaWarmsIt()
    {
        Assert.True(Rebuild(ColdAirOverWarmSea with { WarmingPerBlock = 0.01 }) > Rebuild(ColdAirOverWarmSea));
    }

    [Fact]
    public void GrowsNothingOverATropicalDesertUnderTheTropicsOwnWarmUpperAir()
    {
        Assert.False(TropicalDesert.Convection().At(0, 0, 0).Triggered);
    }

    [Fact]
    public void CountsNoWindFromAnotherSideTowardAGustsSea()
    {
        var gust = new WindSample(0, 10, 0, null, null, 0);

        Assert.Equal(6, new WindSample(8, 6, 0, null, null, 0).AlongMps(gust), 9);
        Assert.Equal(0, new WindSample(0, -10, 0, null, null, 0).AlongMps(gust));
    }
}
