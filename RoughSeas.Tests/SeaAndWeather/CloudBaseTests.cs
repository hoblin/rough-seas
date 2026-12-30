using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.AirBudget;

namespace RoughSeas.Tests.SeaAndWeather;

public class CloudBaseTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Grams = ConvectionPlace.Grams;
    private const double Celsius = 20, DryAloft = 0.3, HumidAloft = 0.7, Exactly = 1e-9;
    private const double StretchSeconds = 3 * 3600, FrictionMetres = 1000, TropopauseMetres = 11000;

    private static readonly AirConfig Config = Fixtures.Config().Air;
    private static readonly AirStep Stretch = new(X: 0, Z: 0, Hours: 0, WindX: 5, WindZ: 0, StretchSeconds, new Surface(Celsius, Celsius, Wetness: 1, SeaShare: 1),
        ConvergeMps: 0, ClimbMps: 0, GlideMps: 0);

    private static Air Air(double vapourGrams, double footMetres, double upperShare = DryAloft) =>
        ConvectionPlace.Over(new LowerAir(Celsius, vapourGrams / Grams), ConvectionPlace.Aloft(Celsius, upperShare, footMetres));

    /// <summary>Lets both layers take their sides of what crosses their cloud base, and says what of the upper air's cloud water grew to rain.</summary>
    private static double Cross(Air air, bool stirred)
    {
        var crossing = new CloudBase(Config).Between(air.Lower, air.Upper, Stretch, stirred);
        air.Lower.Receive(crossing, air.Upper.SurfacePascals);
        return air.Upper.Receive(crossing, Stretch, FrictionMetres, TropopauseMetres, air.Lower);
    }

    [Theory]
    [InlineData(4, 500)]
    [InlineData(10, 1500)]
    public void KeepsAllTheAirsWaterAsItsBaseRisesOrSinks(double vapourGrams, double footMetres)
    {
        var air = Air(vapourGrams, footMetres, HumidAloft);
        var water = AllWater(air);

        var rained = Cross(air, stirred: true);

        Assert.Equal(water, AllWater(air) + rained, precision: 9);
    }

    [Fact]
    public void KeepsAllTheAirsHeatAsItsBaseRisesThroughDryAir()
    {
        const double dryGrams = 4, footMetres = 500;
        var air = Air(dryGrams, footMetres);
        var heat = ThetaKg(air);

        Cross(air, stirred: true);

        Assert.Equal(heat, ThetaKg(air), tolerance: Exactly * heat);
    }

    [Fact]
    public void MovesTheBaseOfAStirredLowerAirToWhereItsAirCondenses()
    {
        const double dewPointCelsius = 12, lawrencesMetres = 1000, footMetres = 500, tolerance = 25;
        var air = ConvectionPlace.Over(new LowerAir(Celsius, Moisture.Saturation(dewPointCelsius, Sea)), ConvectionPlace.Aloft(Celsius, DryAloft, footMetres));

        Cross(air, stirred: true);

        Assert.Equal(lawrencesMetres, air.Upper.FootMetres, tolerance);
    }

    [Fact]
    public void HoldsTheBaseOfAStableLowerAirWhereItStoodAndTradesItNoAir()
    {
        const double vapourGrams = 4, footMetres = 500;
        var air = Air(vapourGrams, footMetres);
        var (foot, celsius, humidity) = (air.Upper.FootPascals, air.Lower.Celsius, air.Lower.Humidity);

        Cross(air, stirred: false);

        Assert.Equal(foot, air.Upper.FootPascals);
        Assert.Equal(celsius, air.Lower.Celsius, precision: 9);
        Assert.Equal(humidity, air.Lower.Humidity, precision: 12);
    }
}
