using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class SkyTests
{
    private const double Celsius = 15, VapourGrams = 8, Hours = 3;
    private const double RadiativeSinkingMps = -0.006;

    private static readonly AirConfig Config = Fixtures.Config().Air;

    private static Air AfterAStretch(double glideMps)
    {
        var air = new Air(Celsius, VapourGrams / ConvectionPlace.Grams,
            0.6 * ConvectionPlace.Overhead.VapourOver(Config.SurfacePascals, Celsius, 0, Config.BoundaryLayerMetres).Holds);
        var step = new AirStep(0, 0, 0, WindX: 5, WindZ: 0, Seconds: Hours * 3600, Under: default, ConvergeMps: 0, ClimbMps: 0, glideMps);
        new Sky(Config, ConvectionPlace.Overhead, (_, _) => 0).Meet(air, step);
        return air;
    }

    [Fact]
    public void DriesTheColumnWhereTheFreeAirSinks()
    {
        Assert.True(AfterAStretch(RadiativeSinkingMps).HumidityAbove < AfterAStretch(0).HumidityAbove);
    }

    [Fact]
    public void KeepsTheColumnsVapourWhereALowLiftsIt()
    {
        Assert.Equal(AfterAStretch(0).HumidityAbove, AfterAStretch(-RadiativeSinkingMps).HumidityAbove, 9);
    }
}
