using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class LowLifeTests
{
    private const double Kilo = 1000;
    private const double Midlatitude = 0.5;
    private const double Tropics = 15.0 / 90;
    private const double Wavelength = 4000 * Kilo;
    private const double EyewallMetres = 40 * Kilo;
    private const double SeedPascals = 200;
    private const double Day = 24;
    private static readonly double EyewallRatio = Fixtures.Config().Lows.WarmCore.EyewallRatio;

    private sealed class Even(double gradientPer1000Km, double celsius, double seaShare, double seaCelsius) : ISurroundings
    {
        public Around At(double x, double z, double hours) => new(gradientPer1000Km / 1e6, 0, celsius, seaShare, seaCelsius);

        public void Forget() { }
    }

    private sealed class Crossing(double warmEastOf, double coolEastOf) : ISurroundings
    {
        public Around At(double x, double z, double hours) => x < coolEastOf && x > warmEastOf ? new(0, 0, 28, 1, 29) : new(0, 0, 18, 1, 20);

        public void Forget() { }
    }

    private static LowLife Field(double latitude, ISurroundings around, double eastMps = 0, double ascentMps = 0.01, double shearMps = 0) =>
        new(Fixtures.Config().Lows, new Globe(z => latitude - z * 1e-9, Fixtures.BlockMetres), around, (_, _, _) => (eastMps, 0),
            (_, _, _) => ascentMps, (_, _, _) => shearMps, new SystemWind(Fixtures.Config().Lows, 1.225), 1.225);

    private static PressureSystem Live(LowLife lows, bool isLow = true) => isLow
        ? lows.Live(lows.Seed<Low>((0, 0, 0), 0, Wavelength, EyewallMetres), 0, 0, Wavelength, SeedPascals)
        : lows.Live(lows.Seed<High>((0, 0, 0), 0, Wavelength, EyewallMetres), 0, 0, Wavelength, SeedPascals);

    private static LowState Deepest(PressureSystem low) => low.Track.MaxBy(state => state.BroadPascals + low.TightPascals(state.TightMps, 1.225));

    [Fact]
    public void DeepensFurtherOnASharperContrastOfWarmAndColdAir()
    {
        var sharp = Live(Field(Midlatitude, new Even(gradientPer1000Km: 12, celsius: 5, seaShare: 1, seaCelsius: 8)));
        var mild = Live(Field(Midlatitude, new Even(gradientPer1000Km: 6, celsius: 5, seaShare: 1, seaCelsius: 8)));
        Assert.InRange(Deepest(sharp).BroadPascals / 100, 20, 70);
        Assert.True(Deepest(sharp).BroadPascals > Deepest(mild).BroadPascals);
    }

    [Fact]
    public void FillsWhereTheAirHasNoContrast()
    {
        var low = Live(Field(Midlatitude, new Even(gradientPer1000Km: 0, celsius: 5, seaShare: 1, seaCelsius: 8)));
        Assert.All(low.Track.Skip(1), state => Assert.True(state.BroadPascals < SeedPascals));
    }

    [Fact]
    public void BuildsNoWarmCoreOverSeaBelowTheGenesisWarmth()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 23, seaShare: 1, seaCelsius: 25)));
        Assert.Equal(0, low.Track.Max(state => state.TightMps));
    }

    [Fact]
    public void SpinsAWarmCoreDownOnceItCrossesOntoCoolWater()
    {
        var lows = Field(Tropics, new Crossing(warmEastOf: double.NegativeInfinity, coolEastOf: 3000), eastMps: 5);
        var low = lows.Live(lows.Seed<Low>((0, 0, 0), 0, Wavelength, EyewallMetres), 0, 0, Wavelength, SeedPascals);
        var peak = low.Track.Max(state => state.TightMps);
        Assert.True(peak > 30);
        Assert.True(low.Track.Last(state => state.TightMps > 0).TightMps < peak / 2);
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
        Assert.Equal(74.7, low.Track.Max(state => state.TightMps) * EyewallRatio, 1);
    }

    [Fact]
    public void IntensifiesAWarmCoreNoFasterThanTheFastestOnRecord()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 1, seaCelsius: 29), shearMps: 5));
        var fastest = low.Track.Zip(low.Track.Skip(1), (from, to) => (to.TightMps - from.TightMps) * EyewallRatio / low.StepHours).Max();
        Assert.InRange(fastest, 0.5, 2);
    }

    [Fact]
    public void TearsAWarmCoreApartInStrongShear()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 1, seaCelsius: 29), shearMps: 20));
        Assert.True(low.Track.Max(state => state.TightMps) * EyewallRatio < Fixtures.Config().Lows.Names[^1].MinMps);
    }

    [Fact]
    public void DeepensACoreAsMeasuredStormsOfItsWindAre()
    {
        var (pascals, _) = Fixtures.Config().Lows.Holland.Of(75 / EyewallRatio, 1.225);
        Assert.Equal(114, pascals / 100, 0);
    }

    [Fact]
    public void BuildsNoWarmCoreOnTheEquator()
    {
        var low = Live(Field(2.0 / 90, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 1, seaCelsius: 29)));
        Assert.Equal(0, low.Track.Max(state => state.TightMps));
    }

    [Fact]
    public void BuildsNoWarmCoreOverLand()
    {
        var low = Live(Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 0, seaCelsius: 29)));
        Assert.Equal(0, low.Track.Max(state => state.TightMps));
    }

    [Fact]
    public void RaisesAHighOnTheSameContrastOnlyAsFarAsBalanceHolds()
    {
        var high = Live(Field(Midlatitude, new Even(gradientPer1000Km: 12, celsius: 5, seaShare: 1, seaCelsius: 8)), isLow: false);
        Assert.Equal(8, Deepest(high).BroadPascals / 100, 0);
    }

    [Fact]
    public void BuildsNoWarmCoreUnderSinkingAir()
    {
        var lows = Field(Tropics, new Even(gradientPer1000Km: 0, celsius: 28, seaShare: 1, seaCelsius: 29), ascentMps: -0.01);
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
