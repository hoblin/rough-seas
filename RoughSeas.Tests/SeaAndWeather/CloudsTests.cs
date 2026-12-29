using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class CloudsTests
{
    private const double Celsius = 15;
    private const double HumidGrams = 9, DryGrams = 4;
    private const double ColumnOverKilometre = 1.2;

    private static readonly SeaWeatherConfig Config = Fixtures.Config();
    private static readonly Clouds Clouds = new(Config.Sky, Config.Air, ConvectionPlace.Overhead);

    private static AirState Air(double vapourGrams, double liftedMetres = 0, double columnCooledKelvin = 0) =>
        new(Celsius, DayKelvin: 0, vapourGrams / ConvectionPlace.Grams, AboveCelsius: Celsius - columnCooledKelvin, AloftKelvin: 0, liftedMetres, RainedKgPerKg: 0,
            UsualCelsius: Celsius, HumidityAbove: ColumnOverKilometre * vapourGrams / ConvectionPlace.Grams);

    private static CloudCover Over(AirState air, Sounding? cumulus = null) => Clouds.Of(air, cumulus);

    [Fact]
    public void LeavesTheSkyClearOverDryAir()
    {
        Assert.True(Over(Air(DryGrams)).Cover < 0.05);
    }

    [Fact]
    public void CloudsOverAsTheAirIsLiftedAheadOfALow()
    {
        var resting = Over(Air(HumidGrams));
        var lifted = Over(Air(HumidGrams, liftedMetres: 800, columnCooledKelvin: 4));

        Assert.True(lifted.LayerCover > resting.LayerCover);
        Assert.True(lifted.LayerOpticalDepth > resting.LayerOpticalDepth);
    }

    [Fact]
    public void LetsLessLightThroughTheCloudOfWetterAir()
    {
        var lifted = Over(Air(HumidGrams, liftedMetres: 800, columnCooledKelvin: 4));
        var wetter = Over(Air(HumidGrams + 2, liftedMetres: 800, columnCooledKelvin: 4));

        Assert.True(wetter.Transmits(Config.Sky.Optics) < lifted.Transmits(Config.Sky.Optics));
    }

    [Fact]
    public void RaisesAFieldOfCumulusAsDeepAsTheThermalsCarryAir()
    {
        var air = Air(HumidGrams);
        var sounding = ConvectionPlace.Overhead.Lift(new SurfaceAir(Celsius + 3, air.Humidity), Config.Air.SurfacePascals, Celsius, 0, 0) with { ElMetres = 2000 };

        var clouds = Over(air, sounding);

        Assert.True(clouds.CumulusCover > 0);
        Assert.Equal(2000 - sounding.LclMetres, clouds.CumulusMetres);
    }
}
