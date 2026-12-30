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
        var water = AirBudget.AllWater(MuggyAfternoon.Air());

        var (air, rain) = MuggyAfternoon.AfterStorms();

        Assert.True(rain.Fallen > 0);
        Assert.Equal(water, AirBudget.AllWater(air) + rain.Fallen, precision: 9);
    }

    [Fact]
    public void WarmsTheColumnByTheHeatOfTheRain()
    {
        var heat = AirBudget.Heat(MuggyAfternoon.Air().Upper);

        var (air, rain) = MuggyAfternoon.AfterStorms();

        Assert.Equal(AirBudget.LatentHeat * rain.Fallen, AirBudget.Heat(air.Upper) - heat, tolerance: 0.01 * AirBudget.LatentHeat * rain.Fallen);
    }

    [Fact]
    public void TakesFromTheAirTheVeryWaterItsStormsRain()
    {
        const double stretchHours = 3;
        var (food, cell) = (MuggyAfternoon.Food(), MuggyAfternoon.Cell());

        var rainedMm = food.StormsPerHour * stretchHours * cell.Water / cell.FuelArea;

        Assert.Equal(MuggyAfternoon.AfterStorms().Rain.Fallen, rainedMm, tolerance: 0.01 * rainedMm);
    }

    [Fact]
    public void FeedsFewerStormsOnceStormsHaveWarmedTheColumn()
    {
        const double warmedKelvin = 2;

        Assert.True((MuggyAfternoon with { AloftKelvin = warmedKelvin }).Food().StormsPerHour < MuggyAfternoon.Food().StormsPerHour);
    }

    [Fact]
    public void FeedsNoneUnderAColumnWarmerThanTheAir()
    {
        const double warmerCelsius = 30;

        Assert.Equal(0, (MuggyAfternoon with { AboveCelsius = warmerCelsius }).Food().StormsPerHour);
    }

    [Fact]
    public void FeedsStormsInTheDarkOnlyWhereTheAirIsLifted()
    {
        var night = MuggyAfternoon with { Sunny = false };

        Assert.Equal(0, night.Food().StormsPerHour);
        Assert.True((night with { LiftMps = StrongLiftMps }).Food().StormsPerHour > 0);
    }

    [Fact]
    public void FeedsShowersInPolarAirAWarmSeaHasWarmed()
    {
        Assert.True(PolarAirOverWarmSea.Food().StormsPerHour > 0);
    }

    [Fact]
    public void FeedsNothingOverASeaColderAndDrierThanTheAirOnIt()
    {
        const double warmSea = 30, coldSea = 10;

        Assert.True((MuggyAfternoon with { SeaShare = 1, WaterCelsius = warmSea }).Food().StormsPerHour > 0);
        Assert.Equal(0, (MuggyAfternoon with { SeaShare = 1, WaterCelsius = coldSea }).Food().StormsPerHour);
    }

    [Fact]
    public void FeedsNothingOverADesertHoweverHot()
    {
        Assert.Equal(0, DesertAfternoon.Food().StormsPerHour);
    }

    /// <summary>What falls a day over an even sea of 28 °C once its air has settled, in a breeze, where the air rises so fast.</summary>
    private static double MmADayOverAWarmSea(double convergeMps)
    {
        const double celsius = 28, vapourGrams = 20, breezeMps = 6, stretchSeconds = 3 * 3600, stretchesADay = 8;
        const int daysToSettle = 20, days = 10;
        var config = Fixtures.Config();
        var place = new ConvectionPlace(celsius, DayKelvin: 0, vapourGrams, AboveCelsius: celsius, SeaShare: 1, WaterCelsius: celsius, Tropics: 1);
        var (air, rain) = (place.Air(), new Rain(config.Air));
        var (sea, sky, storms) = (new OpenSea(config.Air, config.Lows.Surface.Ratio), new Sky(config.Air, Overhead, (_, _) => 1), place.Convection());
        var step = new AirStep(X: 0, Z: 0, Hours: 0, breezeMps, WindZ: 0, stretchSeconds, new Surface(celsius, celsius, Wetness: 1, SeaShare: 1), convergeMps, ClimbMps: 0, GlideMps: 0);
        double RainsOver(int more)
        {
            var before = rain.Fallen;
            for (var stretch = 0; stretch < more * stretchesADay; stretch++)
            {
                sea.Meet(air.Lower, step, air.Upper.FootMetres);
                air.Lower.Settle(air.Upper.SurfacePascals);
                var stirred = storms.Stirs(AirState.Of(air), step) || air.Lower.StirredByWind(breezeMps, celsius, air.Upper.FootMetres, air.Upper.SurfacePascals);
                sky.Meet(air, step, rain, stirred);
                storms.Meet(air, step, rain);
            }
            return rain.Fallen - before;
        }
        RainsOver(daysToSettle);
        return RainsOver(days) / days;
    }

    // To be rewritten as a feature test in #430.
    // /// <summary>The tropical oceans get 3 to 5 mm of rain a day on the mean, about what their sky's heat loss condenses.</summary>
    // [Fact]
    // public void GoesOnRainingOverAnEvenWarmSeaByWhatItsSkyLoses()
    // {
    //     const double leastMm = 3, mostMm = 5;
    // 
    //     Assert.InRange(MmADayOverAWarmSea(convergeMps: 0), leastMm, mostMm);
    // }

    [Fact]
    public void RainsHardestWhereTheWindsMeetAndNotAtAllWhereTheyPart()
    {
        const double convergeMps = 0.005;

        Assert.True(MmADayOverAWarmSea(convergeMps) > MmADayOverAWarmSea(convergeMps: 0));
        Assert.Equal(0, MmADayOverAWarmSea(-convergeMps));
    }

    [Fact]
    public void CondensesLessOfTheAirsVapourInALowCloudThanInATallOne()
    {
        static double Condensed(ConvectionPlace place) => place.Food().CondensedHumidity * Grams / place.VapourGramsPerKg;

        Assert.True(PolarAirOverWarmSea.Food().Sounding.ElMetres < MuggyAfternoon.Food().Sounding.ElMetres);
        Assert.True(Condensed(PolarAirOverWarmSea) < Condensed(MuggyAfternoon));
    }
}
