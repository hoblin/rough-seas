using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class SkyLookTests
{
    private const int RegionSize = 512;
    private const long Seed = 1234;
    private const double WindX = 8;
    private const double Tropopause = 11000;
    private const double Pascals = 101325;
    private const double CumulusCover = 0.2;

    private static readonly SkyConfig Sky = Fixtures.Config().Sky;

    private static readonly SeaSample FairWeather = new(WindX: WindX, WindZ: 0, StormPresence: 0, RainMmPerHour: 0, WaveHeight: 0.5, WavePeriod: 4, CurrentX: 0,
        CurrentZ: 0, WaterCelsius: 12, Depth: 30, Clouds: new CloudCover(LayerCover: 0, LayerOpticalDepth: 0, CumulusCover, CumulusOpticalDepth: 30, CumulusMetres: 1000),
        Humidity: 0.008);

    private double hours = 10.05;

    private SkyLook Look(SeaSample sample, params ConvectiveCell[] cells)
    {
        var clock = new SeaClock(() => hours, () => 0.5, () => 60);
        var map = new SeaMap(Fixtures.Config(), clock, () => RegionSize, () => 0, () => Fixtures.BlockMetres);
        var side = RegionSize / Fixtures.Config().Map.CellBlocks;
        map.Receive(SeaMapSnapshot.Of(0, 0, hours, 4, side, Enumerable.Repeat(sample, side * side).ToArray(), storms: new StormsNear(cells, Light: [])));
        return new SkyLook(Sky, map, Seed, Tropopause);
    }

    private static IEnumerable<(double X, double Z)> Tiles =>
        from i in Enumerable.Range(0, RegionSize / SkyLook.TileBlocks)
        from j in Enumerable.Range(0, RegionSize / SkyLook.TileBlocks)
        select ((i + 0.5) * SkyLook.TileBlocks, (j + 0.5) * SkyLook.TileBlocks);

    [Fact]
    public void ShowsPlayersSideBySideOneSky()
    {
        var mine = Look(FairWeather);
        var theirs = Look(FairWeather);

        Assert.All(Tiles, tile => Assert.Equal(mine.TileAt(tile.X, tile.Z), theirs.TileAt(tile.X, tile.Z)));
    }

    [Fact]
    public void CoversAsMuchOfTheSkyWithCumulusAsTheirCover()
    {
        var sky = Look(FairWeather);

        var heaps = Tiles.Count(tile => sky.TileAt(tile.X, tile.Z).Flat == 0) / (double)Tiles.Count();

        Assert.InRange(heaps, CumulusCover - 0.07, CumulusCover + 0.07);
    }

    [Fact]
    public void DriftsTheCumulusWithTheWind()
    {
        var generation = Sky.CumulusGenerationHours;
        hours = Math.Floor(hours / generation) * generation + generation / 10;
        var laterHours = generation / 2;
        var before = Look(FairWeather);
        var drifted = Tiles.Where(tile => tile.X < RegionSize / 2).Select(tile => before.TileAt(tile.X, tile.Z).Flat == 0).ToArray();
        hours += laterHours;
        var after = Look(FairWeather);
        var blocks = WindX * 3600 / Fixtures.BlockMetres * laterHours;

        Assert.Equal(drifted, Tiles.Where(tile => tile.X < RegionSize / 2).Select(tile => after.TileAt(tile.X + blocks, tile.Z).Flat == 0).ToArray());
    }

    [Fact]
    public void RaisesAThunderstormsTowerUntilItsRainBegins()
    {
        var clear = FairWeather with { Clouds = default };
        hours = 0.4;
        var cell = StormCells.Cell(x: 100, z: 100);
        var growing = Look(clear, cell).TileAt(100, 100);
        hours = 1.5;
        var raining = Look(clear, cell).TileAt(100, 100);

        Assert.Equal(0, growing.Flat);
        Assert.True(growing.Thickness > 0);
        Assert.Equal(0, raining.Flat);
        Assert.True(raining.Thickness > growing.Thickness);
        Assert.Equal(1, raining.Opacity, 2);
    }

    [Fact]
    public void DimsTheDayUnderAThickerCloud()
    {
        var thin = Look(FairWeather with { Clouds = new CloudCover(1, 2, 0, 0, 0) });
        var thick = Look(FairWeather with { Clouds = new CloudCover(1, 60, 0, 0, 0) });

        Assert.True(thick.LightThrough(100, 100) < thin.LightThrough(100, 100));
        Assert.True(thick.TileAt(100, 100).Brightness < thin.TileAt(100, 100).Brightness);
    }

    [Fact]
    public void FogsMoistAirOverWaterColderThanItsDewPoint()
    {
        var sky = Look(FairWeather);

        Assert.True(sky.ExtinctionPerMetre(100, 100, groundCelsius: 6, Pascals) > 10 * sky.ExtinctionPerMetre(100, 100, groundCelsius: 16, Pascals));
    }

    [Fact]
    public void DimsTheViewInRain()
    {
        Assert.True(Look(FairWeather with { RainMmPerHour = 8 }).ExtinctionPerMetre(100, 100, 16, Pascals) > Look(FairWeather).ExtinctionPerMetre(100, 100, 16, Pascals));
    }

    [Fact]
    public void DrawsTheFarSkyBeyondTheSnapshotsAsTheSnapshotsWouldHave()
    {
        const int nodes = 4;
        var overcast = FairWeather with { Clouds = new CloudCover(1, 30, 0, 0, 0) };
        var clock = new SeaClock(() => hours, () => 0.5, () => 60);
        var near = new SeaMap(Fixtures.Config(), clock, () => RegionSize, () => 0, () => Fixtures.BlockMetres);
        var far = new SeaMap(Fixtures.Config(), clock, () => RegionSize, () => 0, () => Fixtures.BlockMetres);
        var side = RegionSize / Fixtures.Config().Map.CellBlocks;
        near.Receive(SeaMapSnapshot.Of(1, 0, hours, 4, side, Enumerable.Repeat(overcast, side * side).ToArray()));
        far.Receive(SkyField.Of(1, 0, hours, nodes, Enumerable.Repeat(overcast, nodes * nodes).ToArray()));
        var (x, z) = (RegionSize * 1.5, RegionSize * 0.5);

        Assert.True(new SkyLook(Sky, far, Seed, Tropopause).Covers(x, z));
        Assert.Equal(new SkyLook(Sky, near, Seed, Tropopause).TileAt(x, z), new SkyLook(Sky, far, Seed, Tropopause).TileAt(x, z));
    }
}
