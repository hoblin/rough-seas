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
        Assert.Equal(MuggyAfternoon.Humidity + MuggyAfternoon.HumidityAbove, air.Humidity + air.HumidityAbove + rain.Fallen, precision: 12);
    }

    /// <summary>A millimetre of rain gives the air over a square metre 2.5 MJ, and that air, up to a midlatitude tropopause, weighs 8 tonnes: 0.31 K.</summary>
    [Fact]
    public void WarmsTheColumnByTheHeatOfTheRain()
    {
        const double kelvinPerMm = 0.31, kilometreOfAirKg = 1150;
        var (air, rain) = MuggyAfternoon.AfterStorms();
        var warmed = air.AboveCelsius - MuggyAfternoon.AboveCelsius + air.AloftKelvin;

        Assert.Equal(kelvinPerMm, warmed / (rain.Fallen * kilometreOfAirKg), tolerance: 0.02);
    }

    [Fact]
    public void TakesFromTheAirTheVeryWaterItsStormsRain()
    {
        const double stretchHours = 3;
        var air = Fixtures.Config().Air;
        var (food, cell) = (MuggyAfternoon.Food(), MuggyAfternoon.Cell());
        var layer = food.Sounding.SurfacePascals - Overhead.Pascals(food.Sounding.SurfacePascals, food.ColumnCelsius, air.BoundaryLayerMetres);

        var rainedMm = food.StormsPerHour * stretchHours * cell.Water / cell.FuelArea;

        Assert.Equal(MuggyAfternoon.AfterStorms().Rain.Fallen * layer / Moisture.Gravity, rainedMm, tolerance: 0.01 * rainedMm);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(-4)]
    public void HoldsTheTopOfTheColumnWhereItWasAsItSinksAndRises(double footKelvin)
    {
        var air = new Air(MuggyAfternoon.AboveCelsius, humidity: 0, humidityAbove: 0);
        air.MoveAbove(footKelvin);
        var moved = MuggyAfternoon with { AboveCelsius = air.AboveCelsius, AloftKelvin = air.AloftKelvin };
        static double Cape(ConvectionPlace place) => place.Food().Sounding.Cape;
        static double TopCelsius(ConvectionPlace place) => Overhead.Lift(new SurfaceAir(Celsius: 60, Humidity: 0.02), Sea, place.AboveCelsius, place.AloftKelvin, tropics: 0).TopCelsius;

        Assert.Equal(TopCelsius(MuggyAfternoon), TopCelsius(moved), precision: 6);
        Assert.Equal(Math.Sign(-footKelvin), Math.Sign(Cape(moved) - Cape(MuggyAfternoon)));
    }

    [Fact]
    public void FeedsNoneUnderAColumnThatHasSunkOntoTheAir()
    {
        var sunk = new Air(MuggyAfternoon.AboveCelsius, humidity: 0, humidityAbove: 0);
        sunk.MoveAbove(footKelvin: 6);

        Assert.Equal(0, (MuggyAfternoon with { AboveCelsius = sunk.AboveCelsius, AloftKelvin = sunk.AloftKelvin }).Food().StormsPerHour);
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
        Assert.True((MuggyAfternoon with { SeaShare = 1, WaterCelsius = 30 }).Food().StormsPerHour > 0);
        Assert.Equal(0, (MuggyAfternoon with { SeaShare = 1, WaterCelsius = 10 }).Food().StormsPerHour);
    }

    [Fact]
    public void FeedsNothingOverADesertHoweverHot()
    {
        Assert.Equal(0, DesertAfternoon.Food().StormsPerHour);
    }

    /// <summary>What storms rain a day over an even sea of 28 °C once its column has settled, in a breeze, where the air rises so fast.</summary>
    private static double MmADayOverAWarmSea(double convergeMps)
    {
        const double celsius = 28, breezeMps = 6, stretchSeconds = 3 * 3600, stretchesADay = 8, kilometreOfAirKg = 1150;
        const int daysToSettle = 20, days = 10;
        var config = Fixtures.Config();
        var place = new ConvectionPlace(celsius, DayKelvin: 0, VapourGramsPerKg: 20, AboveCelsius: celsius, SeaShare: 1, WaterCelsius: celsius, Tropics: 1);
        var (air, rain) = (new Air(celsius, place.Humidity, place.HumidityAbove), new Rain(config.Air, Overhead));
        var (sea, sky, storms) = (new OpenSea(config.Air, config.Lows.Surface.Ratio), new Sky(config.Air, Overhead, (_, _) => 1), place.Convection());
        var step = new AirStep(X: 0, Z: 0, Hours: 0, breezeMps, WindZ: 0, stretchSeconds, new Surface(celsius, celsius, Wetness: 1, SeaShare: 1), convergeMps, ClimbMps: 0, GlideMps: 0);
        double RainsOver(int more)
        {
            var before = rain.Fallen;
            for (var stretch = 0; stretch < more * stretchesADay; stretch++)
            {
                sea.Meet(air, step);
                sky.Meet(air, step);
                storms.Meet(air, step, rain);
            }
            return (rain.Fallen - before) * kilometreOfAirKg;
        }
        RainsOver(daysToSettle);
        return RainsOver(days) / days;
    }

    /// <summary>The tropical oceans get 3 to 5 mm of rain a day on the mean, about what their sky's heat loss condenses.</summary>
    [Fact]
    public void GoesOnStormingOverAnEvenWarmSeaByWhatItsSkyLoses()
    {
        Assert.InRange(MmADayOverAWarmSea(convergeMps: 0), 3, 5);
    }

    [Fact]
    public void StormsHardestWhereTheWindsMeetAndNotAtAllWhereTheyPart()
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
