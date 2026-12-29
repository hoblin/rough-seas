using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class UpglideTests
{
    private const double FreshMps = 10;
    private const double SecondsPerDay = 86400;

    /// <summary>How fast clear air sinks as it cools to space, about half a centimetre a second (Hartmann, Global Physical Climatology).</summary>
    private const double SlowestSinkingMps = 0.004, FastestSinkingMps = 0.007;

    private sealed class ColderEast : ISurroundings
    {
        private const double KelvinPerMetre = -1.0 / 100000;

        public Around At(double x, double z, double hours) => new(GradientX: KelvinPerMetre, GradientZ: 0, Celsius: 10, SeaShare: 1, SeaCelsius: 10);

        public void Forget() { }
    }

    private static double Rises(double eastwardMps, double coolingKelvinPerDay = 0, double tropics = 0) =>
        new Upglide(Fixtures.Config().Lows.BuoyancyFrequency, -coolingKelvinPerDay / SecondsPerDay, (_, _, _) => (eastwardMps, 0), new ColderEast(), (_, _) => tropics)
            .MetresPerSecond(x: 0, z: 0, hours: 0);

    [Fact]
    public void LiftsAirAPassingLowBlowsTowardColderAirAndSinksItTowardWarmer()
    {
        Assert.True(Rises(eastwardMps: FreshMps) > 0);
        Assert.True(Rises(eastwardMps: -FreshMps) < 0);
    }

    [Fact]
    public void LiftsItTheFasterTheHarderTheLowBlows()
    {
        Assert.True(Rises(eastwardMps: 2 * FreshMps) > Rises(eastwardMps: FreshMps));
    }

    [Fact]
    public void SinksClearAirAsFastAsItCoolsToSpaceWhereNoLowPasses()
    {
        Assert.InRange(-Rises(eastwardMps: 0, Fixtures.Config().Air.RadiativeCoolingKelvinPerDay), SlowestSinkingMps, FastestSinkingMps);
    }

    [Fact]
    public void LiftsNothingAlongTheTropicsEvenAir()
    {
        Assert.Equal(0, Rises(eastwardMps: FreshMps, tropics: 1));
    }
}
