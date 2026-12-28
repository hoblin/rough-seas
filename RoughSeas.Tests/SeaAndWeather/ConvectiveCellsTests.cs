using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectiveCellsTests
{
    private const double X = 5000, Z = 7000, Hours = 30.5, Range = 1000;

    /// <summary>A steady day with no lift: the fuel comes back slowly, so few seeds grow.</summary>
    private static readonly ConvectionPlace Settled = MuggyAfternoon with { Daytime = _ => 5, LiftMps = 0 };

    private static (double X, double Z) UnderARainingCell(ConvectiveCells cells)
    {
        var cell = cells.Alive(X, Z, Hours, Range).SelectMany(storm => storm.Cells).First(cell => cell.RainMmPerHour(0, Hours) > 0);
        var (cellX, cellZ) = cell.At(Hours);
        return (cellX + World.Blocks(cell.RadiusMetres) / 2, cellZ);
    }

    [Fact]
    public void GrowsTheSameStormsFromTheSameSeedWhoeverAsks()
    {
        var first = Settled.Cells().Alive(X, Z, Hours, Range).Select(storm => (storm.Key, storm.BornHours, storm.Cells.Length)).ToArray();
        var second = Settled.Cells().Alive(X, Z, Hours, Range).Select(storm => (storm.Key, storm.BornHours, storm.Cells.Length)).ToArray();

        Assert.NotEmpty(first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void GivesAPlaceTheSameWeatherWhicheverPlaceWasAskedFirst()
    {
        var (x, z) = UnderARainingCell(Settled.Cells());
        var neighbourFirst = Settled.Cells();
        neighbourFirst.At(x + 600, z - 600, Hours);

        Assert.Equal(Settled.Cells().At(x, z, Hours), neighbourFirst.At(x, z, Hours));
    }

    [Fact]
    public void RainsAtAPlaceWhatEveryStormRoundItRains()
    {
        var cells = Settled.Cells();
        var (x, z) = UnderARainingCell(cells);
        var expected = cells.Alive(x, z, Hours, Range)
            .SelectMany(storm => storm.Cells)
            .Where(cell => cell.IsAlive(Hours))
            .Sum(cell =>
            {
                var (cellX, cellZ) = cell.At(Hours);
                return cell.RainMmPerHour(World.Metres(Math.Sqrt((x - cellX) * (x - cellX) + (z - cellZ) * (z - cellZ))), Hours);
            });

        Assert.True(expected > 0);
        Assert.Equal(expected, cells.At(x, z, Hours).RainMmPerHour, 6);
    }
}
