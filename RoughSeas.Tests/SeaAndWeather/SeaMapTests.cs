using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class SeaMapTests
{
    private const int RegionSize = 512;
    private const double X = 100;
    private const double Z = 100;
    private static readonly SeaSample Drizzle =
        new(WindX: 4, WindZ: 2, StormPresence: 0, RainMmPerHour: 2.28, WaveHeight: 0.5, WavePeriod: 4, CurrentX: 0, CurrentZ: 0, WaterCelsius: 12);

    /// <summary>Vanilla rains by what its cloudness has over a half, and its heaviest rain stands for 7.6 mm an hour: 2.28 is 0.3 of that.</summary>
    private const float DrizzlesCloudness = 0.8f;

    private const double WhileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;

    private double hours;
    private double realSeconds;
    private readonly SeaMap map;

    public SeaMapTests()
    {
        var clock = new SeaClock(() => hours, () => 0.5, () => 60);
        map = new SeaMap(Fixtures.Config(), clock, () => RegionSize, () => realSeconds, () => Fixtures.BlockMetres);
    }

    private static int Side => RegionSize / Fixtures.Config().Map.CellBlocks;

    private SeaMapSnapshot Snapshot(params ConvectiveCell[] downpours) =>
        SeaMapSnapshot.Of(0, 0, hours, 4, Side, Enumerable.Repeat(Drizzle, Side * Side).ToArray(), storms: new StormsNear(downpours, Light: []));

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

        Assert.Equal(DrizzlesCloudness, map.RainCloudness(X, Z, hours / 24)!.Value, precision: 3);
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
        const double blocksOff = 16;
        var storm = StormCells.Cell(X, Z);
        hours = WhileRaining;
        map.Receive(Snapshot(storm));

        Assert.Equal(Drizzle.RainMmPerHour + StormCells.DownpourMmPerHour, map.Sample(X, Z).RainMmPerHour, precision: 6);
        Assert.Equal(Drizzle.RainMmPerHour + storm.RainMmPerHour(blocksOff * Fixtures.BlockMetres, hours), map.Sample(X + blocksOff, Z).RainMmPerHour, precision: 6);
    }

    [Fact]
    public void BlowsAndChillsBehindAGustFrontItsSnapshotCarriesAsTheStormItselfDoes()
    {
        const double blocksOff = 10, metresOff = blocksOff * Fixtures.BlockMetres;
        var storm = StormCells.Cell(X, Z, gustMps: 10, chillKelvin: 6);
        hours = WhileRaining;
        map.Receive(Snapshot(storm));

        var behind = map.Sample(X + blocksOff, Z);

        Assert.Equal(Drizzle.WindX + storm.Outflow(metresOff, southMetres: 0, hours).X, behind.WindX, precision: 6);
        Assert.Equal(-storm.Cooling(metresOff, hours), behind.AirWarmth, precision: 6);
        Assert.Equal(Drizzle.WindX, map.LargeWind(X + blocksOff, Z).X, precision: 6);
        Assert.Equal(storm.Cooling(metresOff, hours), behind.ChillKelvin, precision: 6);
    }

    [Fact]
    public void StrikesUnderAThunderstormItsSnapshotCarriesAsTheStormItselfDoes()
    {
        var storm = StormCells.Cell(X, Z, strikesPerMinute: 1);
        hours = WhileRaining;
        map.Receive(Snapshot(storm));

        Assert.True(map.Sample(X, Z).Strikes > 0);
        Assert.Equal(storm.StrikesAt(metres: 0, hours), map.Sample(X, Z).Strikes, precision: 6);
    }

    [Fact]
    public void RainsNothingFromAThunderstormThatHasRainedOut()
    {
        hours = StormCells.EndsAt;
        map.Receive(Snapshot(StormCells.Cell(X, Z)));

        Assert.Equal(Drizzle.RainMmPerHour, map.Sample(X, Z).RainMmPerHour, precision: 6);
    }
}
