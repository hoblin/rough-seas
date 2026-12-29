using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectionTests
{
    /// <summary>The rising of the air under a deepening low, well over what sets a parcel off.</summary>
    private const double StrongLiftMps = 0.05;
    private const double SinkingMps = -0.02;
    private const double CloudBaseMetres = 1000;

    [Fact]
    public void GivesAParcelAKickWhereTheAirRisesAndNoneWhereItSinks()
    {
        Assert.True(Config.Trigger.Kelvin(StrongLiftMps, CloudBaseMetres) > 0);
        Assert.Equal(0, Config.Trigger.Kelvin(SinkingMps, CloudBaseMetres));
    }

    [Fact]
    public void HandsTheRainAllTheWaterStormsTakeFromTheAir()
    {
        var (air, rain) = MuggyAfternoon.AfterStorms();

        Assert.True(rain.Fallen > 0);
        Assert.Equal(MuggyAfternoon.VapourGramsPerKg, (air.Humidity + rain.Fallen) * Grams, precision: 9);
    }

    [Fact]
    public void WarmsTheColumnByTheHeatOfTheRain()
    {
        Assert.True(MuggyAfternoon.AfterStorms().Air.AloftKelvin > 0);
    }

    [Fact]
    public void FeedsFewerStormsOnceStormsHaveWarmedTheColumn()
    {
        Assert.True((MuggyAfternoon with { AloftKelvin = 2 }).Food().StormsPerHour < MuggyAfternoon.Food().StormsPerHour);
    }

    [Fact]
    public void FeedsNoneUnderAColumnWarmerThanTheAir()
    {
        Assert.Equal(0, (MuggyAfternoon with { AboveCelsius = 30 }).Food().StormsPerHour);
    }

    [Fact]
    public void FeedsStormsInTheDarkOnlyWhereTheAirIsLifted()
    {
        var night = MuggyAfternoon with { Sunny = false };

        Assert.False(night.Food().Triggered);
        Assert.True((night with { LiftMps = StrongLiftMps }).Food().Triggered);
    }

    [Fact]
    public void FeedsShowersInPolarAirAWarmSeaHasWarmed()
    {
        Assert.True(PolarAirOverWarmSea.Food().StormsPerHour > 0);
    }

    [Fact]
    public void FeedsNothingOverADesertHoweverHot()
    {
        Assert.False(DesertAfternoon.Food().Triggered);
    }

    [Fact]
    public void CondensesLessOfTheAirsVapourInALowCloudThanInATallOne()
    {
        static double Condensed(ConvectionPlace place) => place.Food().CondensedHumidity * Grams / place.VapourGramsPerKg;

        Assert.True(PolarAirOverWarmSea.Food().Sounding.ElMetres < MuggyAfternoon.Food().Sounding.ElMetres);
        Assert.True(Condensed(PolarAirOverWarmSea) < Condensed(MuggyAfternoon));
    }

    [Fact]
    public void CountsAWindFromTheSideOnlyByItsPartAlongAGustAndOneAgainstItNotAtAll()
    {
        static WindSample Wind(double eastMps, double southMps) => new(eastMps, southMps, Presence: 0, Storm: null, StormCode: null, Pascals: 0);
        var southwardGust = Wind(eastMps: 0, southMps: 10);

        Assert.Equal(6, Wind(eastMps: 8, southMps: 6).AlongMps(southwardGust), precision: 9);
        Assert.Equal(0, Wind(eastMps: 0, southMps: -10).AlongMps(southwardGust));
    }
}
