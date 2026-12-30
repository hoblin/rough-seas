using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.AirBudget;

namespace RoughSeas.Tests.SeaAndWeather;

public class RainTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Celsius = 20, Humid = 0.9, Dry = 0.4;
    private const int CloudLevelsAboveTheFoot = 4;

    /// <summary>A moderate rain out of a cloud, a few millimetres in an hour (AMS Glossary, Rain).</summary>
    private const double CloudRainKg = 3;

    /// <summary>The cloud water of a stratiform cloud, a few tenths of a gram a kilogram (Wood 2012, MWR 140).</summary>
    private const double CloudWater = 0.5 / ConvectionPlace.Grams;

    private static readonly AirConfig Config = Fixtures.Config().Air;
    private static readonly AirStep AnHour = new(X: 0, Z: 0, Hours: 0, WindX: 5, WindZ: 0, Seconds: 3600, new Surface(Celsius, Celsius, Wetness: 1, SeaShare: 1),
        ConvergeMps: 0, ClimbMps: 0, GlideMps: 0);

    /// <summary>An air as humid as so much of saturation, under a cloud a few levels over its cloud base.</summary>
    private static Air UnderACloud(double share)
    {
        var lower = new LowerAir(Celsius, share * Moisture.Saturation(Celsius, Sea));
        var upper = ConvectionPlace.Aloft(Celsius, share, lower.Metres(Sea, double.PositiveInfinity));
        return ConvectionPlace.Over(lower, WithCloud(upper, (upper.FootLevel + CloudLevelsAboveTheFoot, CloudWater)));
    }

    private static double Reaches(Air air, Rain rain)
    {
        var before = rain.Fallen;
        rain.Fall(air, CloudRainKg, AnHour);
        return rain.Fallen - before;
    }

    [Fact]
    public void EvaporatesIntoTheDryAirUnderItsCloudAndCoolsIt()
    {
        var air = UnderACloud(Dry);
        var (humidity, celsius) = (air.Lower.Humidity, air.Lower.Celsius);

        var reached = Reaches(air, new Rain(Config));

        Assert.True(reached < CloudRainKg);
        Assert.True(air.Lower.Humidity > humidity);
        Assert.True(air.Lower.Celsius < celsius);
    }

    [Fact]
    public void GivesTheAirUnderItsCloudAllTheWaterThatDoesNotReachTheGround()
    {
        var air = UnderACloud(Dry);
        var water = AllWater(air);

        var reached = Reaches(air, new Rain(Config));

        Assert.Equal(water + CloudRainKg, AllWater(air) + reached, precision: 9);
    }

    [Fact]
    public void ReachesTheGroundLessThroughDrierAir()
    {
        Assert.True(Reaches(UnderACloud(Dry), new Rain(Config)) < Reaches(UnderACloud(Humid), new Rain(Config)));
    }

    [Fact]
    public void ReachesTheGroundMoreOnceItsAirHasDrunk()
    {
        var (air, rain) = (UnderACloud(Dry), new Rain(Config));

        var first = Reaches(air, rain);

        Assert.True(Reaches(air, rain) > first);
    }
}
