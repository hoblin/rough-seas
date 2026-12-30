using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class LowerAirTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Grams = ConvectionPlace.Grams;
    private const double Celsius = 10, VapourGrams = 6;

    /// <summary>The air a kilometre deep over a square metre, kg.</summary>
    private const double KilometreOfAirKg = 1150;

    /// <summary>The dry adiabatic lapse rate, g / c_p, 9.8 K a kilometre (AMS Glossary).</summary>
    private const double DryAdiabatKelvinPerKm = 9.8;

    /// <summary>A tenth more vapour than it holds saturated, as air chilled from below comes to hold.</summary>
    private const double Supersaturated = 1.1;

    private static LowerAir Mild() => new(Celsius, VapourGrams / Grams);

    [Fact]
    public void TakesOnTheSeasWarmthAndWaterBySoMuchOfTheWay()
    {
        const double seaCelsius = 20, seaGrams = 14, halfway = 0.5, daysKelvin = 4;
        const double halfwayCelsius = 15, halfwayGrams = 10, halfTheDaysKelvin = 2;
        var air = new LowerAir(Celsius, VapourGrams / Grams, daysKelvin);

        air.MixWith(seaCelsius, seaGrams / Grams, halfway);

        Assert.Equal(halfwayCelsius, air.Celsius, precision: 9);
        Assert.Equal(halfwayGrams, air.Humidity * Grams, precision: 9);
        Assert.Equal(halfTheDaysKelvin, air.DayKelvin, precision: 9);
    }

    [Fact]
    public void KeepsTheDaysWarmthWhenTheGroundGrowsColderThanIt()
    {
        const double warmestKelvin = 5, warmestCelsius = Celsius + warmestKelvin;
        var air = Mild();
        air.Stir(warmestKelvin, share: 1);
        air.Stir(groundKelvin: -3, share: 1);

        Assert.Equal(warmestCelsius, air.WarmCelsius, precision: 9);
    }

    [Fact]
    public void RadiatesTheDaysWarmthAwayAndNoMore()
    {
        var air = Mild();
        air.Stir(groundKelvin: 1, share: 1);
        air.Radiate(3);

        Assert.Equal(Celsius, air.WarmCelsius, precision: 9);
    }

    [Fact]
    public void CoolsByTheDryAdiabatAsASlopeLiftsItAndWarmsBackAsItComesDown()
    {
        const double kilometre = 1000, tolerance = 0.05;
        var air = Mild();

        air.Climb(kilometre);
        var climbed = air.Celsius;
        air.Climb(-kilometre);

        Assert.Equal(Celsius - DryAdiabatKelvinPerKm, climbed, tolerance);
        Assert.Equal(Celsius, air.Celsius, precision: 9);
    }

    [Fact]
    public void CondensesWhatItHoldsBeyondSaturationIntoFogWarmedByItsLatentHeat()
    {
        var air = new LowerAir(Celsius, Supersaturated * Moisture.Saturation(Celsius, Sea));
        var water = air.Humidity + air.Fog;

        air.Settle(Sea);

        Assert.True(air.Foggy);
        Assert.Equal(water, air.Humidity + air.Fog, precision: 12);
        Assert.True(air.Celsius > Celsius);
    }

    [Fact]
    public void ClearsItsFogOnceTheDayHasWarmedIt()
    {
        const double fogGrams = 0.5, sunKelvin = 5;
        var air = new LowerAir(Celsius, Moisture.Saturation(Celsius, Sea), fog: fogGrams / Grams);
        var water = air.Humidity + air.Fog;

        air.Stir(sunKelvin, share: 1);
        air.Settle(Sea);

        Assert.False(air.Foggy);
        Assert.Equal(water, air.Humidity, precision: 12);
    }

    [Fact]
    public void TakesUpMoreRainBeforeItSaturatesTheDrierItIsAndNoneSaturated()
    {
        static double Shortfall(double share) => new LowerAir(Celsius, share * Moisture.Saturation(Celsius, Sea)).Shortfall(KilometreOfAirKg, Sea);

        Assert.True(Shortfall(0.5) > Shortfall(0.8));
        Assert.Equal(0, Shortfall(1), precision: 12);
    }

    [Fact]
    public void TakesUpNoMoreRainThanHalfWhatItLacksAtTheGround()
    {
        const double share = 0.5;
        var lacks = (1 - share) * Moisture.Saturation(Celsius, Sea) * KilometreOfAirKg;

        Assert.InRange(new LowerAir(Celsius, share * Moisture.Saturation(Celsius, Sea)).Shortfall(KilometreOfAirKg, Sea), 0, lacks / 2);
    }

    [Fact]
    public void CoolsByTheHeatItTakesToEvaporateRainIntoIt()
    {
        const double rainKg = 1;
        var air = Mild();

        air.Evaporate(rainKg, KilometreOfAirKg);

        Assert.Equal(VapourGrams / Grams * KilometreOfAirKg + rainKg, air.Humidity * KilometreOfAirKg, precision: 9);
        Assert.Equal(AirBudget.LatentHeat * rainKg, AirBudget.SpecificHeat * (Celsius - air.Celsius) * KilometreOfAirKg, tolerance: 0.01 * AirBudget.LatentHeat * rainKg);
    }

    /// <summary>Stratified air turns turbulent under a bulk Richardson number of a quarter (Miles 1961; Howard 1961): a gale stirs air a cold sea chills, a breeze doesn't.</summary>
    [Fact]
    public void IsStirredByAGaleOverColderWaterButNotByABreeze()
    {
        const double colderWater = Celsius - 2, metres = 500, galeMps = 20, breezeMps = 3;
        var air = Mild();

        Assert.True(air.StirredByWind(galeMps, colderWater, metres, Sea));
        Assert.False(air.StirredByWind(breezeMps, colderWater, metres, Sea));
    }
}
