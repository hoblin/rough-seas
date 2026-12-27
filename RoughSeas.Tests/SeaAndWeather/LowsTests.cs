using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class LowsTests
{
    private const double Kilo = 1000;
    private const double Midlatitude = 0.5;
    private const double Tropics = 15.0 / 90;
    private const double Wavelength = 4000 * Kilo;
    private const double EyewallMetres = 40 * Kilo;
    private const double SeedPascals = 200;
    private const double Day = 24;

    private sealed class Even(double gradientPer1000Km, double celsius, double seaShare, double seaCelsius) : ISurroundings
    {
        public Around At(double x, double z, double hours) => new(gradientPer1000Km / 1e6, 0, celsius, seaShare, seaCelsius);

        public void Forget() { }
    }

    private static Lows Field(double latitude, ISurroundings around, double eastMps = 0) =>
        new(Fixtures.Config().Lows, 1234, new Globe(z => latitude - z * 1e-9, Fixtures.BlockMetres), around, (_, _, _) => (eastMps, 0), (_, _) => 1, (_, _, _) => 0.01, 1.225);

    private static Low Live(Lows lows, bool isLow = true) => lows.Live((0, 0, 0), isLow, 0, 0, 0, Wavelength, EyewallMetres, SeedPascals);

    private static LowState Deepest(Low low) => low.Track.MaxBy(state => state.BroadPascals + low.TightPascals(state.TightMps, 1.225));

    [Fact]
    public void DeepensOnASharpContrastOfWarmAndColdAir()
    {
        var low = Live(Field(Midlatitude, new Even(gradientPer1000Km: 12, celsius: 5, seaShare: 1, seaCelsius: 8)));
        Assert.Equal(69, Deepest(low).BroadPascals / 100, 0);
    }

    [Fact]
    public void FillsWhereTheAirHasNoContrast()
    {
        var low = Live(Field(Midlatitude, new Even(gradientPer1000Km: 0, celsius: 5, seaShare: 1, seaCelsius: 8)));
        Assert.Equal(SeedPascals, Deepest(low).BroadPascals, 6);
    }

    [Fact]
    public void GrowsNoFrontalLowInTheTropics()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 12, celsius: 22, seaShare: 1, seaCelsius: 22)));
        Assert.Equal(SeedPascals, Deepest(low).BroadPascals, 6);
    }

    [Fact]
    public void GrowsAWarmCoreToTheSeasPotentialIntensity()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 1, seaCelsius: 29)));
        Assert.Equal(74.7, low.Track.Max(state => state.TightMps), 1);
    }

    [Fact]
    public void BuildsNoWarmCoreOverLand()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 0, seaCelsius: 29)));
        Assert.Equal(0, low.Track.Max(state => state.TightMps));
    }

    [Fact]
    public void RaisesAHighOnTheSameContrast()
    {
        var high = Live(Field(Midlatitude, new Even(gradientPer1000Km: 12, celsius: 5, seaShare: 1, seaCelsius: 8)), isLow: false);
        Assert.Equal(76, Deepest(high).BroadPascals / 100, 0);
    }

    [Fact]
    public void BuildsNoWarmCoreUnderSinkingAir()
    {
        var lows = new Lows(Fixtures.Config().Lows, 1234, new Globe(z => Tropics - z * 1e-9, Fixtures.BlockMetres),
            new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 1, seaCelsius: 29), (_, _, _) => (0, 0), (_, _) => 1, (_, _, _) => -0.01, 1.225);
        Assert.Equal(0, Live(lows).Track.Max(state => state.TightMps));
    }

    [Fact]
    public void TravelsWithTheSteeringWind()
    {
        var low = Live(Field(Midlatitude, new Even(gradientPer1000Km: 0, celsius: 5, seaShare: 1, seaCelsius: 8), eastMps: 10));
        var day = low.StateAt(Day);
        Assert.Equal(742, day.X * Fixtures.BlockMetres / Kilo, 0);
        Assert.Equal(-122, day.Z * Fixtures.BlockMetres / Kilo, 0);
    }
}
