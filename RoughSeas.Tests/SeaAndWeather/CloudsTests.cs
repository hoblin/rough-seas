using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class CloudsTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Grams = ConvectionPlace.Grams;
    private const double Celsius = 15;
    private const double HumidGrams = 9, DryGrams = 4;
    private const double HazeCover = 0.05, Overcast = 0.8;

    /// <summary>The humidity of the free troposphere on the mean, about 60 percent of saturation (Manabe and Wetherald 1967).</summary>
    private const double OrdinaryAloft = 0.6;

    /// <summary>A share of saturation that the start's fall with height leaves saturated through the lowest two kilometres.</summary>
    private const double Saturated = 1.25;

    /// <summary>The cloud water of a stratiform cloud, a few tenths of a gram a kilogram (Wood 2012, MWR 140).</summary>
    private const double CloudWater = 0.5 / Grams;

    private static readonly SeaWeatherConfig Config = Fixtures.Config();
    private static readonly Clouds Clouds = new(Config.Sky, Config.Air, ConvectionPlace.Overhead, ConvectionPlace.Levels);

    private static Air Air(double vapourGrams, double upperShare)
    {
        var lower = new LowerAir(Celsius, vapourGrams / Grams);
        return ConvectionPlace.Over(lower, ConvectionPlace.Aloft(Celsius, upperShare, lower.Metres(Sea, double.PositiveInfinity)));
    }

    private static AirState State(Air air) => AirState.Of(air) with { UsualCelsius = Celsius };

    private static CloudCover Over(Air air, Sounding? cumulus = null) => Clouds.Of(State(air), cumulus);

    [Fact]
    public void LeavesTheSkyClearOverDryAir()
    {
        Assert.True(Over(Air(DryGrams, OrdinaryAloft)).Cover < HazeCover);
    }

    [Fact]
    public void CloudsOverWhereTheUpperAirIsSaturated()
    {
        var (ordinary, saturated) = (Over(Air(HumidGrams, OrdinaryAloft)), Over(Air(HumidGrams, Saturated)));

        Assert.True(saturated.LayerCover > ordinary.LayerCover);
        Assert.True(saturated.LayerOpticalDepth > ordinary.LayerOpticalDepth);
    }

    [Fact]
    public void LetsLessLightThroughACloudHoldingMoreWater()
    {
        var air = Air(HumidGrams, Saturated);
        var wetter = ConvectionPlace.Over(air.Lower, AirBudget.WithCloud(air.Upper, (air.Upper.FootLevel + 1, CloudWater)));

        Assert.True(Over(wetter).Transmits(Config.Sky.Optics) < Over(air).Transmits(Config.Sky.Optics));
    }

    [Fact]
    public void StartsItsCloudAtTheLowerAirsCloudBase()
    {
        var air = Air(HumidGrams, Saturated);
        var levels = Clouds.Levels(State(air)).ToArray();

        Assert.Contains(levels, level => level.Share > Overcast);
        Assert.All(levels.Where(level => level.Share > HazeCover), level => Assert.True(!level.Low && level.Metres >= air.Upper.FootMetres));
    }

    [Fact]
    public void RaisesThickerCumulusFromWetterAir()
    {
        const double thermalKelvin = 3, drierGrams = 2;
        Sounding Thermals(Air air) => ConvectionPlace.Overhead.Lift(new SurfaceAir(Celsius + thermalKelvin, air.Lower.Humidity), air.Upper);
        var (dry, wet) = (Air(HumidGrams - drierGrams, OrdinaryAloft), Air(HumidGrams, OrdinaryAloft));

        var (dryCumulus, wetCumulus) = (Over(dry, Thermals(dry)), Over(wet, Thermals(wet)));

        Assert.True(dryCumulus.CumulusCover > 0);
        Assert.True(wetCumulus.CumulusOpticalDepth > dryCumulus.CumulusOpticalDepth);
    }

    [Fact]
    public void LeavesTheUpperAirOfOrdinarySeaAirClear()
    {
        const double seaAirGrams = 8.5, upper = 5000;

        Assert.All(Clouds.Levels(State(Air(seaAirGrams, OrdinaryAloft))).Where(level => level.Metres > upper), level => Assert.True(level.Share < HazeCover));
    }
}
