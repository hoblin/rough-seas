using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class SeaMapTests
{
    private const int RegionSize = 512;
    private const double X = 100;
    private const double Z = 100;
    private static readonly SeaSample Drizzle = new(4, 2, 0, 2.28, 0.5, 4, 0, 0, 12);

    private double hours;
    private double realSeconds;
    private readonly SeaMap map;

    public SeaMapTests()
    {
        var clock = new SeaClock(() => hours, () => 0.5, () => 60);
        map = new SeaMap(Fixtures.Config(), clock, () => RegionSize, () => realSeconds, () => Fixtures.BlockMetres);
    }

    private static int Side => RegionSize / Fixtures.Config().Map.CellBlocks;

    private static readonly ConvectiveCell Thunderstorm = new(X, Z, 0, 0, 0, 5000, 12000, 0.1, 1, 1.5, 80, 0, 0, 0, 0, 10000, 0);

    private SeaMapSnapshot Snapshot(params ConvectiveCell[] storms) =>
        SeaMapSnapshot.Of(0, 0, hours, 4, Side, Enumerable.Repeat(Drizzle, Side * Side).ToArray(), convective: storms);

    private void Send() => map.Receive(Snapshot());

    [Fact]
    public void RainsFromTheMapWhileTheCalendarRacesAsInSleep()
    {
        for (var refresh = 0; refresh < 10; refresh++)
        {
            Send();
            realSeconds += 5;
            hours += 23;
        }

        Assert.Equal(0.8f, map.RainCloudness(X, Z, hours / 24)!.Value, 3);
    }

    [Fact]
    public void TakesNoWeatherFromARegionsStoredSnapshotOfDaysAgo()
    {
        var stored = Snapshot();
        hours += 72;

        map.Restore(stored);

        Assert.Null(map.RainCloudness(X, Z, hours / 24));
    }

    [Fact]
    public void ForgetsARegionTheServerStoppedSending()
    {
        Send();
        realSeconds += 61;

        Assert.Null(map.RainCloudness(X, Z, hours / 24));
    }

    [Fact]
    public void RainsUnderAThunderstormItsSnapshotCarriesAsTheStormItselfRains()
    {
        hours = 0.5;
        map.Receive(Snapshot(Thunderstorm));

        Assert.Equal(2.28 + 80, map.Sample(X, Z).RainMmPerHour, 6);
        Assert.Equal(2.28 + Thunderstorm.RainMmPerHour(16 * Fixtures.BlockMetres, hours), map.Sample(X + 16, Z).RainMmPerHour, 6);
    }

    [Fact]
    public void BlowsAndChillsBehindAGustFrontItsSnapshotCarries()
    {
        hours = 0.1;
        map.Receive(Snapshot(new ConvectiveCell(X, Z, 0, 0, 0, 5000, 12000, 0.1, 1, 1.5, 80, 10 * Math.Cbrt(5000), 0, 6, 0, 10000, 0)));

        var behind = map.Sample(X + 10, Z);

        Assert.Equal(8, behind.WindX, 6);
        Assert.Equal(2, behind.WindZ, 6);
        Assert.Equal(-3.6, behind.AirWarmth, 6);
    }

    [Fact]
    public void RainsNothingFromAThunderstormThatHasRainedOut()
    {
        hours = 2;
        map.Receive(Snapshot(Thunderstorm));

        Assert.Equal(2.28, map.Sample(X, Z).RainMmPerHour, 6);
    }
}
