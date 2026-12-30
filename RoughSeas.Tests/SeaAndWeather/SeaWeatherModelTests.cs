using RoughSeas.SeaAndWeather;
using RoughSeas.Tests.Climate;

namespace RoughSeas.Tests.SeaAndWeather;

public class SeaWeatherModelTests
{
    private const double X = 512000;
    private const double DaysPerSample = 4;

    private static readonly SeaWeatherModel Model = Fixtures.Model(seed: 42);
    private static readonly Func<double, double> Latitude = ClimateFixtures.Latitude(42);

    private static double ZAt(double degrees) =>
        Enumerable.Range(0, 4000).Select(i => 312000.0 + i * 100).OrderBy(z => Math.Abs(Latitude(z) * 90 - degrees)).ThenBy(z => Math.Abs(z - 512000)).First();

    private static readonly (double X, double Z, double Hours)[] Samples =
        Enumerable.Range(0, 5).Select(i => (X + i * 1777, ZAt(45) - i * 913, 2000.0 + i * 7.3)).ToArray();

    private static (double X, double Z) YearMean(double z)
    {
        var winds = Enumerable.Range(0, (int)(Fixtures.HoursPerYear / Fixtures.HoursPerDay / DaysPerSample))
            .Select(sample => Model.LargeWind(X, z, sample * DaysPerSample * Fixtures.HoursPerDay)).ToArray();
        return (winds.Average(wind => wind.X), winds.Average(wind => wind.Z));
    }

    private static double Eastward(double z, double towardX) => towardX * Model.Globe.NorthZ(z) * -1;

    [Fact]
    public void ComputesTheSameWeatherFromTheSameSeed()
    {
        var other = Fixtures.Model(seed: 42);

        Assert.All(Samples, sample =>
        {
            Assert.Equal(Model.Wind(sample.X, sample.Z, sample.Hours), other.Wind(sample.X, sample.Z, sample.Hours));
            Assert.Equal(Model.RainMmPerHour(sample.X, sample.Z, sample.Hours), other.RainMmPerHour(sample.X, sample.Z, sample.Hours));
        });
    }

    [Fact]
    public void ComputesTheSameCurrentsFromTheSameSeed()
    {
        var other = Fixtures.Model(seed: 42);

        Assert.All(Samples, sample => Assert.Equal(Model.Current(sample.X, sample.Z, 0), other.Current(sample.X, sample.Z, 0)));
    }

    [Fact]
    public void ComputesOtherWeatherFromAnotherSeed()
    {
        var other = Fixtures.Model(seed: 43);

        Assert.Contains(Samples, sample => Model.Wind(sample.X, sample.Z, sample.Hours) != other.Wind(sample.X, sample.Z, sample.Hours));
    }

    [Fact]
    public void BlowsTheWesterliesInMidlatitudesOverTheYear()
    {
        var z = ZAt(45);
        Assert.InRange(Eastward(z, YearMean(z).X), 3, 10);
    }

    [Fact]
    public void BlowsTheTradesFromTheEastInTheTropicsOverTheYear()
    {
        var z = ZAt(15);
        Assert.InRange(Eastward(z, YearMean(z).X), -10, -3);
    }

    [Fact]
    public void HoldsAShortStormAfterSteadyWindBriefInTheLongestMean()
    {
        const double steady = 7;
        const double storm = 25;
        var lags = Fixtures.Config().SeaBuildHours;

        var means = SeaWeatherModel.TimeWeightedMeans(storm, lags.Select(lag => (lag, lag <= 2 ? storm : steady)), lags);

        Assert.InRange(means.Last().Mps, steady, steady + 1);
    }

    [Fact]
    public void HoldsAShortStormLongAgoBriefInTheLongestMean()
    {
        const double steady = 7;
        const double storm = 25;
        var config = Fixtures.Config();
        var lags = Enumerable.Range(1, (int)(config.SeaBuildHours.Max() / config.SeaSampleHours))
            .Select(step => step * config.SeaSampleHours)
            .Concat(config.SeaBuildHours).Distinct().Order();

        var means = SeaWeatherModel.TimeWeightedMeans(steady, lags.Select(lag => (lag, Math.Abs(lag - 48) <= 1 ? storm : steady)), config.SeaBuildHours);

        Assert.InRange(means.Last().Mps, steady, steady + 1);
    }

    [Fact]
    public void BlowsAGaleWhereAStagedGaleStands()
    {
        var model = Fixtures.Model(seed: 42);
        var z = ZAt(45);
        var gale = model.Lows.Stage(X, z, 1000, peakMps: 22, radiusKm: 300, warmCore: false);
        var wind = model.Wind(X + model.Globe.Blocks(gale.BroadMetres), z, 1000);

        Assert.Equal("gale", wind.StormCode);
        Assert.InRange(new BeaufortScale(Fixtures.Config().Beaufort).ForceAt(wind.Speed).Force, 8, 11);
    }

    [Theory]
    [InlineData(45, 1)]
    [InlineData(-45, -1)]
    public void SpinsALowAgainstTheClockInTheNorthAndWithItInTheSouth(double degrees, int northward)
    {
        var model = Fixtures.Model(seed: 42);
        var z = ZAt(degrees);
        var gale = model.Lows.Stage(X, z, 1000, peakMps: 22, radiusKm: 300, warmCore: false);
        var east = -model.Globe.NorthZ(z) * model.Globe.Blocks(gale.BroadMetres);
        var wind = model.Wind(X + east, z, 1000);

        Assert.Equal(northward, Math.Sign(wind.Z * model.Globe.NorthZ(z)));
    }

    [Theory]
    [InlineData(45, -1)]
    [InlineData(-45, 1)]
    public void VeersAsALowPassesPolewardInTheNorthAndBacksInTheSouth(double degrees, int turn)
    {
        var model = Fixtures.Model(seed: 42);
        var z = ZAt(degrees);
        var gale = model.Lows.Stage(X, z, 1000, peakMps: 22, radiusKm: 300, warmCore: false);
        var (north, reach) = (model.Globe.NorthZ(z), model.Globe.Blocks(gale.BroadMetres));
        var equatorward = z + (degrees > 0 ? -north : north) * reach;
        (double East, double North) Heading(double eastOfCentre)
        {
            var wind = model.Wind(X - north * eastOfCentre, equatorward, 1000);
            return (-north * wind.X, north * wind.Z);
        }
        var (ahead, behind) = (Heading(reach), Heading(-reach));

        Assert.Equal(turn, Math.Sign(ahead.East * behind.North - ahead.North * behind.East));
    }

    [Fact]
    public void RaisesTheAirAndRainsUnderALow()
    {
        var model = Fixtures.Model(seed: 42);
        var z = ZAt(45);
        model.Lows.Stage(X, z, 1000, peakMps: 22, radiusKm: 300, warmCore: false);

        Assert.True(model.Rising.MetresPerSecond(X, z, 1000) > 0);
        Assert.True(model.RainMmPerHour(X, z, 1000) > 0);
    }

    // To be rewritten as a feature test in #430.
    // [Fact]
    // public void SinksTheAirAndHoldsTheRainUnderAHigh()
    // {
    //     var high = Model.Lows.Alive(X, ZAt(35), 2000, 20000).OfType<High>().MaxBy(low => low.StateAt(2000).BroadPascals);
    //     Assert.NotNull(high);
    //     var (x, z) = high.CentreAt(2000);
    // 
    //     Assert.True(Model.Rising.MetresPerSecond(x, z, 2000) < 0);
    //     Assert.Equal(0, Model.RainMmPerHour(x, z, 2000));
    // }

    [Fact]
    public void FindsTheSameLowsUpCloseAsFromAfar()
    {
        var z = ZAt(45);
        var alive = Model.Lows.Alive(X, z, 1000, 20000).OfType<Low>().Take(5).ToArray();

        Assert.NotEmpty(alive);
        Assert.All(alive, low =>
        {
            var (x, centreZ) = low.CentreAt(1000);
            Assert.Contains(low, Model.Lows.Near(x, centreZ, 1000));
        });
    }

    private const double Midsummer = 58 * Fixtures.HoursPerDay, Dawn = 5, Afternoon = 16;

    private static ConvectiveStorm[] StormsOverSummerLand(double clock)
    {
        const int placesEast = 6, daysOn = 4;
        const double apart = 3000, around = 700, mostlyLand = 0.2;
        var places = Enumerable.Range(0, placesEast).SelectMany(east => new[] { 30, 40, 50 }.Select(degrees => (X: X + (east - placesEast / 2) * apart, Z: ZAt(degrees))))
            .Where(at => Model.SeaShareAt(at.X, at.Z) < mostlyLand).ToArray();
        return [.. places.SelectMany(at => Enumerable.Range(0, daysOn).SelectMany(day => Model.SmallStorms.Alive(at.X, at.Z, Midsummer + day * Fixtures.HoursPerDay + clock, around)))];
    }

    // To be rewritten as a feature test in #430.
    // [Fact]
    // public void GrowsThunderstormsOverLandOnSummerAfternoonsAndFewBeforeDawn()
    // {
    //     var afternoon = StormsOverSummerLand(Afternoon);
    // 
    //     Assert.Contains(afternoon, storm => storm.Kind == ConvectiveKind.Thunderstorm);
    //     Assert.True(StormsOverSummerLand(Dawn).Length < afternoon.Length / 4.0);
    // }

    [Fact]
    public void RainsAndBlowsWhereAThunderstormStandsMoreThanTheLargeWeatherDoes()
    {
        const double insideGusts = 0.9;
        var cell = StormsOverSummerLand(Afternoon).SelectMany(storm => storm.Downpours).First();
        var hours = cell.CutHours;
        var (x, z) = cell.At(hours);
        var large = Model.LargeWind(x, z, hours);
        var metres = insideGusts * cell.GustFrontMetres(hours);
        var (downwindX, downwindZ) = (x + Model.Globe.Blocks(metres * large.X / large.Speed), z + Model.Globe.Blocks(metres * large.Z / large.Speed));
        var (wind, largeThere) = (Model.Wind(downwindX, downwindZ, hours), Model.LargeWind(downwindX, downwindZ, hours));

        Assert.True(Model.RainMmPerHour(x, z, hours) > Model.LargeRainMmPerHour(x, z, hours));
        Assert.True((wind.X - largeThere.X) * large.X > 0);
        Assert.True((wind.Z - largeThere.Z) * large.Z > 0);
        Assert.True(Model.GustyWinds(downwindX, downwindZ, hours).First().Mps > largeThere.Speed);
    }

    [Fact]
    public void CarriesItsStormsWithTheFreeWindAndTheThermalWindOverIt()
    {
        var z = ZAt(45);
        var (freeX, _) = Model.Pressure.Free(X, z, Midsummer);
        var (steerX, _) = Model.CellSteering(X, z, Midsummer);
        var warmerSouth = Eastward(z, towardX: 1);

        Assert.True((steerX - freeX) * warmerSouth > 0);
    }
}
