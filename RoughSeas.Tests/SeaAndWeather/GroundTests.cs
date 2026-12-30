using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class GroundTests
{
    private const double HourSeconds = 3600;
    private const double Morning = 9, Afternoon = 16, Evening = 18, WarmestHour = 16;
    private const double SummerCelsius = 25, FrozenCelsius = -15;

    private static readonly Sunshine SummerDay = new(Watts: 800, MeanWatts: 450, DarkShare: 0.4);
    private static readonly Sunshine SummerNight = SummerDay with { Watts = 0 };
    private static readonly Sunshine PolarNight = new(Watts: 0, MeanWatts: 0, DarkShare: 1);

    private static Ground Ground(Sunshine sun, double dayKelvin = 0) => new(Fixtures.Config().Air, (_, _, _) => dayKelvin, (_, _) => sun);

    /// <summary>The lower air over a square metre, a kilometre deep, kg.</summary>
    private const double LowerAirKg = 1150, LowerAirMetres = 1000;

    private static LowerAir AfterAnHourOver(Ground ground, double celsius = SummerCelsius, double wetness = 1, double seaShare = 0)
    {
        var air = new LowerAir(celsius, humidity: 0);
        var under = new Surface(LandCelsius: celsius, WaterCelsius: celsius, wetness, seaShare);
        ground.Meet(air, new AirStep(X: 0, Z: 0, Hours: 0, WindX: 0, WindZ: 0, HourSeconds, under, ConvergeMps: 0, ClimbMps: 0, GlideMps: 0), LowerAirKg);
        return air;
    }

    private static double Evaporated(Sunshine sun, double celsius = SummerCelsius, double wetness = 1, double seaShare = 0) =>
        AfterAnHourOver(Ground(sun), celsius, wetness, seaShare).Humidity;

    private static AirState AirWarmedBy(double dayKelvin) =>
        AirState.Of(ConvectionPlace.Over(new LowerAir(SummerCelsius, humidity: 0, dayKelvin), ConvectionPlace.Aloft(SummerCelsius, share: 0, LowerAirMetres)));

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

    private const double WarmestKelvin = 8;

    /// <summary>Ground that warms and cools through the game's own day.</summary>
    private static Ground Through(Sunshine sun) => new(Fixtures.Config().Air, (_, _, hours) => WarmestKelvin * Fixtures.Daytime(rainfall: 0.5, hours) / Fixtures.Daytime(rainfall: 0.5, WarmestHour), (_, _) => sun);

    [Fact]
    public void SendsThermalsUpFromWhenItHasGrownAsWarmAsTheAirYesterdayLeftUntilTheSunGivesItNoMore()
    {
        var air = AirWarmedBy(dayKelvin: 5);

        Assert.False(Through(SummerDay).Stirs(air, x: 0, z: 0, Morning));
        Assert.True(Through(SummerDay).Stirs(air, x: 0, z: 0, Afternoon));
        Assert.True(Through(SummerDay).Stirs(air, x: 0, z: 0, Evening));
        Assert.False(Through(SummerNight).Stirs(air, x: 0, z: 0, Evening));
    }

    [Fact]
    public void SendsNoThermalsUpUnderASunSoLowThatItLosesMoreHeatThanItGets()
    {
        const double justAboveTheHorizon = 50;

        Assert.False(Through(SummerDay with { Watts = justAboveTheHorizon }).Stirs(AirWarmedBy(dayKelvin: 5), x: 0, z: 0, Evening));
    }
}
