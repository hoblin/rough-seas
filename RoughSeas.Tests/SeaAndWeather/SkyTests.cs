using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.AirBudget;

namespace RoughSeas.Tests.SeaAndWeather;

public class SkyTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Celsius = 15, HumidShare = 0.9, Hours = 3;
    private const int Stretches = 4;

    /// <summary>The free air's rising ahead of a low's warm front, several centimetres a second (Holton and Hakim).</summary>
    private const double FrontsLiftMps = 0.05;

    /// <summary>The cloud water of a stratiform cloud, a few tenths of a gram a kilogram (Wood 2012, MWR 140).</summary>
    private const double CloudWater = 0.5 / ConvectionPlace.Grams;

    private static readonly AirConfig Config = Fixtures.Config().Air;
    private static readonly Sky Sky = new(Config, ConvectionPlace.Overhead, (_, _) => 0);

    private static AirStep Stretch(double glideMps = 0) =>
        new(X: 0, Z: 0, Hours: 0, WindX: 5, WindZ: 0, Seconds: Hours * 3600, new Surface(Celsius, Celsius, Wetness: 1, SeaShare: 1), ConvergeMps: 0, ClimbMps: 0, glideMps);

    private static Air Humid()
    {
        var lower = new LowerAir(Celsius, HumidShare * Moisture.Saturation(Celsius, Sea));
        return ConvectionPlace.Over(lower, ConvectionPlace.Aloft(Celsius, HumidShare, lower.Metres(Sea, double.PositiveInfinity)));
    }

    [Fact]
    public void KeepsAllTheAirsWaterWhileItsLayersMeetAndItsCloudRains()
    {
        var air = Humid();
        var cloudy = ConvectionPlace.Over(air.Lower, WithCloud(air.Upper, (air.Upper.FootLevel + 1, CloudWater)));
        var (rain, water) = (new Rain(Config), AllWater(cloudy));

        Sky.Meet(cloudy, Stretch(), rain, stirred: true);

        Assert.Equal(water, AllWater(cloudy) + rain.Fallen, precision: 9);
    }

    [Fact]
    public void RainsOnTheGroundWhereALowLiftsHumidAirAndNotWhereNothingDoes()
    {
        double Rains(double glideMps)
        {
            var (air, rain) = (Humid(), new Rain(Config));
            for (var stretch = 0; stretch < Stretches; stretch++) Sky.Meet(air, Stretch(glideMps), rain, stirred: true);
            return rain.Fallen;
        }

        Assert.True(Rains(FrontsLiftMps) > 0);
        Assert.Equal(0, Rains(glideMps: 0));
    }
}
