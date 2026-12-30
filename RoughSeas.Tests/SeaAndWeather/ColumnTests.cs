using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class ColumnTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Grams = ConvectionPlace.Grams;

    /// <summary>What a thunderstorm in midlatitudes is told by on a sounding (Stull, Practical Meteorology, 14.4).</summary>
    private const double LeastStormCape = 1000, MostStormCape = 4000;
    private const double LowestAnvilMetres = 9000, HighestAnvilMetres = 13000;

    private static readonly Column Column = ConvectionPlace.Overhead;

    private static SurfaceAir Air(double celsius, double vapourGramsPerKg) => new(celsius, vapourGramsPerKg / Grams);

    private const double ColumnShare = 0.5, FootMetres = 1000;

    private static Sounding Lifted(SurfaceAir air, double columnCelsius, double aloftKelvin = 0) =>
        Column.Lift(air, ConvectionPlace.Aloft(columnCelsius, ColumnShare, FootMetres, aloftKelvin));

    [Fact]
    public void HoldsAsMuchVapourInSaturatedAirAsTheTablesSay()
    {
        const double tabulatedGramsAt20Celsius = 14.5, tabulatedGramsAtFreezing = 3.8;

        Assert.Equal(tabulatedGramsAt20Celsius, Moisture.Saturation(20, Sea) * Grams, tolerance: 0.1);
        Assert.Equal(tabulatedGramsAtFreezing, Moisture.Saturation(0, Sea) * Grams, tolerance: 0.1);
    }

    /// <summary>Saturated over ice at −20 °C the vapour presses 103.2 Pa, over water 125.4 Pa (Buck 1981, JAM 20): 0.63 and 0.77 g/kg at sea level.</summary>
    [Fact]
    public void SaturatesCloudOverIceAtLessVapourThanOverWaterBelowFreezing()
    {
        const double frostCelsius = -20, overIceGrams = 0.63, overWaterGrams = 0.77, tolerance = 0.01, thawCelsius = 5;

        Assert.Equal(overIceGrams, Moisture.CloudSaturation(frostCelsius, Sea) * Grams, tolerance);
        Assert.Equal(overWaterGrams, Moisture.Saturation(frostCelsius, Sea) * Grams, tolerance);
        Assert.Equal(Moisture.Saturation(thawCelsius, Sea), Moisture.CloudSaturation(thawCelsius, Sea));
    }

    [Fact]
    public void FindsAThunderstormsBuoyancyInWarmHumidAir()
    {
        var sounding = Lifted(Air(celsius: 28, vapourGramsPerKg: 14), columnCelsius: 23);

        Assert.InRange(sounding.Cape, LeastStormCape, MostStormCape);
        Assert.InRange(sounding.ElMetres, LowestAnvilMetres, HighestAnvilMetres);
    }

    [Fact]
    public void FindsLessBuoyancyTheMoreStormsHaveWarmedTheColumnAloft()
    {
        double Cape(double aloftKelvin) => Lifted(Air(celsius: 28, vapourGramsPerKg: 18), columnCelsius: 28, aloftKelvin).Cape;

        Assert.True(Cape(aloftKelvin: 4) < Cape(aloftKelvin: 0));
        Assert.True(Cape(aloftKelvin: 8) < Cape(aloftKelvin: 4));
    }

    [Fact]
    public void FindsNoBuoyancyInHalfSaturatedAirNoWarmerThanTheColumn()
    {
        Assert.False(Lifted(Air(celsius: 25, vapourGramsPerKg: 10), columnCelsius: 25).Deep);
    }

    [Fact]
    public void FindsACloudsBaseAtTheGroundInFogAndAKilometreUpInAirEightDegreesOverItsDewPoint()
    {
        const double celsius = 20, dewPoint = 12, metres = 1000;

        Assert.Equal(0, Moisture.CloudBaseMetres(celsius, Moisture.Saturation(celsius, Sea), Sea), tolerance: 1);
        Assert.Equal(metres, Moisture.CloudBaseMetres(celsius, Moisture.Saturation(dewPoint, Sea), Sea), tolerance: 1);
    }

    [Fact]
    public void CoolsHotDryAirByRainToWhatAWetThermometerReadsInIt()
    {
        const double psychrometerReads = 18, chartsTolerance = 1.5;

        Assert.Equal(psychrometerReads, Lifted(Air(celsius: 35, vapourGramsPerKg: 6), columnCelsius: 28).WetBulbCelsius, chartsTolerance);
    }
}
