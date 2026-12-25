using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class SeaMapTests
{
    private const int RegionSize = 512;
    private const double X = 100;
    private const double Z = 100;
    private static readonly SeaSample Shower = new(4, 2, 0, 0.8, 0.5, 4, 0, 0, 12);

    private double hours;
    private double realSeconds;
    private readonly SeaMap map;

    public SeaMapTests()
    {
        var clock = new SeaClock(() => hours, () => 0.5, () => 60);
        map = new SeaMap(Fixtures.Config(), clock, () => RegionSize, () => realSeconds);
    }

    private static int Side => RegionSize / Fixtures.Config().Map.CellBlocks;

    private SeaMapSnapshot Snapshot() => SeaMapSnapshot.Of(0, 0, hours, 4, Side, Enumerable.Repeat(Shower, Side * Side).ToArray());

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
}
