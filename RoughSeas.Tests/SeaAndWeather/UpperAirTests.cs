using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.AirBudget;

namespace RoughSeas.Tests.SeaAndWeather;

public class UpperAirTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Grams = ConvectionPlace.Grams;
    private const double Celsius = 20, FootMetres = 500, Humid = 0.8;
    private const double StretchSeconds = 3 * 3600, FrictionMetres = 1000, TropopauseMetres = 11000;
    private const double Low = 1500, Middle = 4000, High = 8000;

    /// <summary>Rising and sinking of the free air under a passing low or high, a few centimetres a second (Holton and Hakim).</summary>
    private const double LowsLiftMps = 0.05, WindsMeetMps = 0.01;

    /// <summary>A share of saturation that the start's fall with height leaves saturated through the lowest two kilometres, where the air is warmer than freezing.</summary>
    private const double Saturating = 1.25;

    /// <summary>The cloud water of a stratocumulus deck, a few tenths of a gram a kilogram (Wood 2012, MWR 140).</summary>
    private const double DeckWater = 0.5 / Grams;

    private static UpperAir Column(double share = Humid, double celsius = Celsius) => ConvectionPlace.Aloft(celsius, share, FootMetres);

    private static AirStep Stretch(double convergeMps = 0, double glideMps = 0, double seaShare = 1, double seconds = StretchSeconds) =>
        new(X: 0, Z: 0, Hours: 0, WindX: 5, WindZ: 0, seconds, new Surface(Celsius, Celsius, Wetness: 1, seaShare), convergeMps, ClimbMps: 0, glideMps);

    private static double Rise(UpperAir upper, in AirStep step, double inflowHumidity = 0)
    {
        var inflowTheta = upper.ThetaAt(upper.FootLevel);
        return upper.Rise(step, FrictionMetres, TropopauseMetres, inflowTheta, inflowHumidity, inflowCloud: 0);
    }

    private static double KelvinAt(UpperAir upper, int level) => upper.KelvinAt(level, upper.OwnMiddlePascals(level));

    private static double ColumnWater(UpperAir upper)
    {
        var band = upper.Band(upper.FootPascals, toPascals: 0);
        return band.Vapour + band.Cloud;
    }

    [Fact]
    public void StartsHumidNearTheGroundAndDrierAloft()
    {
        var upper = Column();
        double Humidity(double metres) => upper.HumidityAt(upper.Containing(upper.PascalsAt(metres)));

        Assert.True(Humidity(Low) > Humidity(Middle));
        Assert.True(Humidity(Middle) > Humidity(High));
    }

    [Fact]
    public void StartsHoldingLessVapourTheColderItsColumn()
    {
        const double colderKelvin = 5;

        Assert.True(Column(celsius: Celsius - colderKelvin).Vapour < Column().Vapour);
    }

    [Fact]
    public void StandsOnThePressureTheFieldGivesOverTheLowerAirUnderIt()
    {
        const double lowPascals = 98000, justOverTheGround = 10, tolerance = 0.2;
        var lower = new LowerAir(Celsius, 10 / Grams);
        var upper = Column();

        upper.Stand(lowPascals, lower);

        Assert.Equal(lowPascals, upper.PascalsAt(0));
        Assert.Equal(lower.WarmCelsius, upper.CelsiusAt(justOverTheGround), tolerance);
    }

    [Fact]
    public void CarriesTheWaterTheLowerAirBringsUpOnlyAsFastAsTheAirRises()
    {
        const double lowerAirGrams = 14;
        double AboveTheFoot(double convergeMps)
        {
            var upper = Column();
            Rise(upper, Stretch(convergeMps), lowerAirGrams / Grams);
            return WaterAt(upper, upper.FootLevel + 1);
        }

        Assert.Equal(WaterAt(Column(), Column().FootLevel + 1), AboveTheFoot(convergeMps: 0), precision: 12);
        Assert.True(AboveTheFoot(WindsMeetMps) > AboveTheFoot(convergeMps: 0));
        Assert.True(AboveTheFoot(2 * WindsMeetMps) > AboveTheFoot(WindsMeetMps));
    }

    [Fact]
    public void CarriesAnEvenlyMixedDryAirWithoutWarmingOrCoolingIt()
    {
        const double theta = 300;
        var levels = ConvectionPlace.Levels;
        var start = ConvectionPlace.Aloft(Celsius, share: 0, FootMetres);
        var upper = new UpperAir(levels, Sea, start.FootPascals, Enumerable.Repeat(theta, levels.Count).ToArray(), new double[levels.Count], new double[levels.Count]);

        upper.Rise(Stretch(WindsMeetMps, LowsLiftMps), FrictionMetres, TropopauseMetres, theta, inflowHumidity: 0, inflowCloud: 0);

        Assert.All(upper.Thetas.ToArray(), level => Assert.Equal(theta, level, precision: 9));
    }

    [Fact]
    public void DriesAndWarmsWhereTheAirAboveSinksIntoIt()
    {
        var (sunk, still) = (Column(), Column());
        Rise(sunk, Stretch(-WindsMeetMps));
        Rise(still, Stretch());

        Assert.True(sunk.HumidityAt(sunk.FootLevel + 1) < still.HumidityAt(still.FootLevel + 1));
        Assert.True(sunk.CelsiusAt(Low) > still.CelsiusAt(Low));
    }

    [Fact]
    public void RainsFromSaturatedAirALowLiftsAndNotFromAirThatSinks()
    {
        Assert.True(Rise(Column(share: Saturating), Stretch(glideMps: LowsLiftMps)) > Rise(Column(share: Saturating), Stretch()));
        Assert.Equal(0, Rise(Column(share: Saturating), Stretch(glideMps: -LowsLiftMps)));
    }

    [Fact]
    public void CondensesWhatALevelHoldsBeyondSaturationIntoCloudWaterWarmedByItsLatentHeat()
    {
        const double beyondSaturation = 1.3;
        var level = Column().FootLevel + 2;
        var upper = WithVapour(Column(share: Saturating), level, beyondSaturation);
        var (water, kelvin) = (WaterAt(upper, level), KelvinAt(upper, level));

        Rise(upper, Stretch(seconds: 0));

        Assert.True(upper.CloudAt(level) > 0);
        Assert.Equal(water, WaterAt(upper, level), precision: 12);
        Assert.Equal(LatentHeat * upper.CloudAt(level), SpecificHeat * (KelvinAt(upper, level) - kelvin), tolerance: 0.01 * LatentHeat * upper.CloudAt(level));
    }

    [Fact]
    public void RainsNoMoreWaterThanItsCloudLoses()
    {
        var level = Column().FootLevel + 1;
        var upper = WithCloud(Column(share: Saturating), (level, DeckWater));
        var water = ColumnWater(upper);

        var rained = Rise(upper, Stretch());

        Assert.True(rained > 0);
        Assert.Equal(water, ColumnWater(upper) + rained, precision: 9);
    }

    [Fact]
    public void GrowsCloudWaterToRainFasterOverTheSeaThanOverLand()
    {
        static double Rained(double seaShare)
        {
            var level = Column().FootLevel + 1;
            return Rise(WithCloud(Column(share: Saturating), (level, DeckWater)), Stretch(seaShare: seaShare));
        }

        Assert.True(Rained(seaShare: 1) > Rained(seaShare: 0));
    }

    [Fact]
    public void GrowsCloudWaterToRainFasterWithRainFallingThroughIt()
    {
        const int levelsHigher = 1;
        var level = Column().FootLevel + 1;
        var (alone, under) = (WithCloud(Column(share: Saturating), (level, DeckWater)),
            WithCloud(Column(share: Saturating), (level, DeckWater), (level + levelsHigher, DeckWater)));

        Rise(alone, Stretch(seaShare: 0));
        Rise(under, Stretch(seaShare: 0));

        Assert.True(under.CloudAt(level) < alone.CloudAt(level));
    }

    [Fact]
    public void WarmsItsTroposphereByAllTheHeatOfStormsRain()
    {
        const double rainKg = 2;
        var upper = Column();
        var heat = Heat(upper);

        upper.Heat(LatentHeat * rainKg, footShortKelvin: 0, tropics: 0);

        Assert.Equal(LatentHeat * rainKg, Heat(upper) - heat, tolerance: 0.01 * LatentHeat * rainKg);
    }

    [Fact]
    public void WarmsItsColdFootEvenlyBeforeWarmingAloftTheMost()
    {
        const double rainKg = 2, coldFootKelvin = 10, evenly = 1e-9;
        var start = Column();
        var (low, high) = (start.Containing(start.PascalsAt(Low)), start.Containing(start.PascalsAt(High)));
        double Warmed(UpperAir upper, int level) => KelvinAt(upper, level) - KelvinAt(start, level);
        var (coldFoot, warmFoot) = (Column(), Column());

        coldFoot.Heat(LatentHeat * rainKg, coldFootKelvin, tropics: 0);
        warmFoot.Heat(LatentHeat * rainKg, footShortKelvin: 0, tropics: 0);

        Assert.Equal(Warmed(coldFoot, low), Warmed(coldFoot, high), evenly);
        Assert.True(Warmed(warmFoot, high) > Warmed(warmFoot, low));
    }
}
