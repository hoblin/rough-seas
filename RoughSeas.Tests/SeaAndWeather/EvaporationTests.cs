using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class EvaporationTests
{
    private const double MidsummerSun = 480;
    private const double MidwinterSun = 120;

    private static readonly DaySwing WetGroundsAfternoon = new(Celsius: 3, DryGroundCelsius: 8);

    private static double VapourGramsAKilogram(DaySwing day, double airCelsius, double sun, double wetness = 0.8) =>
        new Evaporation(Fixtures.Config().Air).Of(day, airCelsius, wetness, sun).Vapour * 1000;

    [Fact]
    public void TurnsTheHeatAWetSummerDayDoesNotShowIntoVapour()
    {
        Assert.Equal(2.01, VapourGramsAKilogram(WetGroundsAfternoon, 25, MidsummerSun), 2);
    }

    [Fact]
    public void EvaporatesLittleFromFrozenGroundUnderAWintersSun()
    {
        Assert.InRange(VapourGramsAKilogram(WetGroundsAfternoon, -15, MidwinterSun), 0, 0.2);
    }

    [Fact]
    public void EvaporatesNothingWithoutTheSun()
    {
        Assert.Equal(0, VapourGramsAKilogram(WetGroundsAfternoon, 5, sun: 0));
    }

    [Fact]
    public void EvaporatesNothingFromDryGround()
    {
        Assert.Equal(0, VapourGramsAKilogram(new DaySwing(8, 8), 25, MidsummerSun, wetness: 0));
    }

    [Fact]
    public void EvaporatesNothingAtNight()
    {
        Assert.Equal(0, VapourGramsAKilogram(new DaySwing(-3, -8), 25, MidsummerSun));
    }
}
