using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class RainTests
{
    private const double Celsius = 20;
    private const double LiftMps = 0.01;
    private const double HumidGrams = 12, DryGrams = 4;

    private static double MmPerHour(double vapourGramsPerKg, double liftedMetres = 0, double risingMps = LiftMps, double dayKelvin = 0) =>
        new Rain(Fixtures.Config().Air, ConvectionPlace.Overhead).MmPerHour(
            new AirState(Celsius, dayKelvin, vapourGramsPerKg / ConvectionPlace.Grams, AboveCelsius: Celsius, AloftKelvin: 0, liftedMetres, RainedKgPerKg: 0, UsualCelsius: Celsius, HumidityAbove: 0),
            risingMps);

    [Fact]
    public void FallsFromHumidAirThatRisesAndNotFromAirThatSinks()
    {
        Assert.True(MmPerHour(HumidGrams) > 0);
        Assert.Equal(0, MmPerHour(HumidGrams, risingMps: -LiftMps));
    }

    [Fact]
    public void FallsFromDryAirOnlyOnceItHasBeenLiftedToItsClouds()
    {
        Assert.Equal(0, MmPerHour(DryGrams));
        Assert.True(MmPerHour(DryGrams, liftedMetres: 2000) > 0);
    }

    [Fact]
    public void FallsHarderTheFasterTheAirRises()
    {
        Assert.True(MmPerHour(HumidGrams, risingMps: 2 * LiftMps) > MmPerHour(HumidGrams));
    }

    [Fact]
    public void FallsLessOnceTheDaysWarmthHasRaisedItsCloudBase()
    {
        Assert.True(MmPerHour(HumidGrams, dayKelvin: 5) < MmPerHour(HumidGrams));
    }
}
