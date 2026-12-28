using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class UpglideTests
{
    private const int StepBlocks = 500;

    private static double CelsiusFallingEast(double x, double z, double hours) => 10 - Fixtures.BlockMetres * x / 100000;

    private static Upglide Glide(double eastMps, double heating = 0) =>
        new(new Globe(_ => 0.5, Fixtures.BlockMetres), 0.01, heating, (_, _, _) => (eastMps, 0), CelsiusFallingEast, StepBlocks);

    [Fact]
    public void LiftsAirBlownTowardColderAir()
    {
        Assert.Equal(0.0346, Glide(eastMps: 10).MetresPerSecond(0, 0, 0), 4);
    }

    [Fact]
    public void SinksStillAirAsItCoolsToSpace()
    {
        Assert.Equal(-0.0060, Glide(eastMps: 0, heating: -1.5 / 86400).MetresPerSecond(0, 0, 0), 4);
    }

    [Fact]
    public void SinksAirBlownTowardWarmerAir()
    {
        Assert.Equal(-0.0346, Glide(eastMps: -10).MetresPerSecond(0, 0, 0), 4);
    }
}
