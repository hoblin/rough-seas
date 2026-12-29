using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class GroundTests
{
    private const double HourSeconds = 3600;
    private const double Morning = 9, Afternoon = 15;
    private const double SummerCelsius = 25, FrozenCelsius = -15;

    private static readonly Sunshine SummerDay = new(Watts: 800, MeanWatts: 450, DarkShare: 0.4);
    private static readonly Sunshine SummerNight = SummerDay with { Watts = 0 };
    private static readonly Sunshine PolarNight = new(Watts: 0, MeanWatts: 0, DarkShare: 1);

    private static Ground Ground(Sunshine sun, double dayKelvin = 0) => new(Fixtures.Config().Air, (_, _, _) => dayKelvin, (_, _) => sun, Fixtures.HoursPerDay);

    private static Air AfterAnHourOver(Ground ground, double celsius = SummerCelsius, double wetness = 1, double seaShare = 0)
    {
        var air = new Air(celsius, humidity: 0, humidityAbove: 0);
        var under = new Surface(LandCelsius: celsius, WaterCelsius: celsius, wetness, seaShare);
        ground.Meet(air, new AirStep(X: 0, Z: 0, Hours: 0, WindX: 0, WindZ: 0, HourSeconds, under, ConvergeMps: 0, ClimbMps: 0, GlideMps: 0));
        return air;
    }

    private static double Evaporated(Sunshine sun, double celsius = SummerCelsius, double wetness = 1, double seaShare = 0) =>
        AfterAnHourOver(Ground(sun), celsius, wetness, seaShare).Humidity;

    private static AirState AirWarmedBy(double dayKelvin) => new(SummerCelsius, dayKelvin, Humidity: 0, SummerCelsius, AloftKelvin: 0, LiftedMetres: 0, RainedKgPerKg: 0, SummerCelsius);

    [Fact]
    public void EvaporatesMoreTheWetterItIsAndNothingWhenDry()
    {
        Assert.True(Evaporated(SummerDay) > Evaporated(SummerDay, wetness: 0.5));
        Assert.Equal(0, Evaporated(SummerDay, wetness: 0));
    }

    [Fact]
    public void EvaporatesLessFromFrozenGroundThanFromWarmUnderTheSameSun()
    {
        Assert.True(Evaporated(SummerDay, FrozenCelsius) < Evaporated(SummerDay));
    }

    [Fact]
    public void GoesOnEvaporatingInTheDarkByTheHeatItHeldButFarLess()
    {
        Assert.InRange(Evaporated(SummerNight), double.Epsilon, Evaporated(SummerDay) / 2);
    }

    [Fact]
    public void EvaporatesNothingInThePolarNight()
    {
        Assert.Equal(0, Evaporated(PolarNight));
    }

    [Fact]
    public void GivesNothingWhereAllIsSea()
    {
        Assert.Equal(0, Evaporated(SummerDay, seaShare: 1));
    }

    [Fact]
    public void WarmsTheAirByDay()
    {
        const double warmerKelvin = 5;

        Assert.Equal(SummerCelsius + warmerKelvin, AfterAnHourOver(Ground(SummerDay, warmerKelvin)).WarmCelsius, precision: 9);
    }

    [Fact]
    public void SendsThermalsUpInTheMorningOnlyOnceItIsAsWarmAsTheAirYesterdayLeft()
    {
        var ground = Ground(SummerDay, dayKelvin: 3);

        Assert.False(ground.Stirs(AirWarmedBy(dayKelvin: 5), x: 0, z: 0, Morning));
        Assert.True(ground.Stirs(AirWarmedBy(dayKelvin: 2), x: 0, z: 0, Morning));
    }

    [Fact]
    public void SendsThermalsUpAllAfternoonAndNoneWithoutTheSun()
    {
        var air = AirWarmedBy(dayKelvin: 5);

        Assert.True(Ground(SummerDay, dayKelvin: 3).Stirs(air, x: 0, z: 0, Afternoon));
        Assert.False(Ground(SummerNight, dayKelvin: 3).Stirs(air, x: 0, z: 0, Afternoon));
    }
}
