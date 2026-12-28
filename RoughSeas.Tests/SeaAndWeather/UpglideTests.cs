using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class UpglideTests
{
    /// <summary>A country a kelvin colder every 100 km to the east.</summary>
    private sealed class ColderEast : ISurroundings
    {
        public Around At(double x, double z, double hours) => new(-1e-5, 0, 10, 1, 10);

        public void Forget() { }
    }

    private static double Glide(double passingEastMps, double heating = 0, double tropics = 0) =>
        new Upglide(0.01, heating, (_, _, _) => (passingEastMps, 0), new ColderEast(), (_, _) => tropics).MetresPerSecond(0, 0, 0);

    [Fact]
    public void LiftsAirAPassingLowBlowsTowardColderAir()
    {
        Assert.Equal(0.0346, Glide(passingEastMps: 10), 4);
    }

    [Fact]
    public void SinksAirAPassingLowBlowsTowardWarmerAir()
    {
        Assert.Equal(-0.0346, Glide(passingEastMps: -10), 4);
    }

    [Fact]
    public void SinksTheAirAsItCoolsToSpaceWhereNoLowPasses()
    {
        Assert.Equal(-0.0060, Glide(passingEastMps: 0, heating: -1.5 / 86400), 4);
    }

    [Fact]
    public void LiftsNothingAlongTheTropicsEvenAir()
    {
        Assert.Equal(0, Glide(passingEastMps: 10, tropics: 1), 4);
    }
}
