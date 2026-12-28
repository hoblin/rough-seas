using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectiveCellsTests
{
    private const double X = 5000, Z = 7000, Hours = 30.5, Range = 1000;

    /// <summary>The gust constant of a front blowing 10 m/s as it leaves a 5 km cell's rain.</summary>
    private static readonly double TenMpsAtFiveKm = 10 * Math.Cbrt(5000);

    /// <summary>A steady day with no lift: the fuel comes back slowly, so few seeds grow.</summary>
    private static readonly ConvectionPlace Settled = MuggyAfternoon with { Daytime = _ => 5, LiftMps = 0 };

    private static (double X, double Z) UnderARainingCell(ConvectiveCells cells)
    {
        var cell = cells.Alive(X, Z, Hours, Range).SelectMany(chain => chain.Cells).First(cell => cell.RainMmPerHour(0, Hours) > 0);
        var (cellX, cellZ) = cell.At(Hours);
        return (cellX + World.Blocks(cell.RadiusMetres) / 2, cellZ);
    }

    [Fact]
    public void GrowsTheSameChainsFromTheSameSeedWhoeverAsks()
    {
        var first = Settled.Cells().Alive(X, Z, Hours, Range).Select(chain => (chain.Key, chain.BornHours, chain.Cells.Length)).ToArray();
        var second = Settled.Cells().Alive(X, Z, Hours, Range).Select(chain => (chain.Key, chain.BornHours, chain.Cells.Length)).ToArray();

        Assert.NotEmpty(first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void GivesAPlaceTheSameWeatherWhicheverPlaceWasAskedFirst()
    {
        var (x, z) = UnderARainingCell(Settled.Cells());
        var neighbourFirst = Settled.Cells();
        neighbourFirst.At(x + 600, z - 600, Hours);

        var alone = Settled.Cells().At(x, z, Hours);

        Assert.True(alone.RainMmPerHour > 0);
        Assert.Equal(alone, neighbourFirst.At(x, z, Hours));
    }

    [Fact]
    public void FindsAChainInAFastWindWhereItHasTravelled()
    {
        var windy = Settled with { SteerX = 20, LiftMps = 0.02 };
        var chain = windy.Cells().Alive(X, Z, Hours, Range).First(chain => chain.DiesHours > Hours + 2);
        var (laterX, laterZ) = chain.Cells.First(cell => cell.IsAlive(Hours + 2)).At(Hours + 2);

        Assert.Contains(chain.Key, windy.Cells().Alive(laterX, laterZ, Hours + 2, 10).Select(found => found.Key));
    }

    [Fact]
    public void AddsTheRainAndGustsOfCellsSideBySideAndFeelsTheColdestChill()
    {
        ConvectiveCell west = new(0, 0, 0, 0, 0, 5000, 12000, 1, 2, 3, 80, TenMpsAtFiveKm, 0, 6, 0, 10000, 0);
        ConvectiveCell east = new(10, 0, 0, 0, 0, 5000, 12000, 1, 2, 3, 40, TenMpsAtFiveKm, 0, 4, 0, 10000, 0);

        var between = ConvectionHere.Of([west, east], 3, 0, 1, 200);

        Assert.Equal(115.8400, between.RainMmPerHour, 4);
        Assert.Equal(-1.6, between.GustX, 6);
        Assert.Equal(0, between.GustZ, 6);
        Assert.Equal(5.28, between.CoolingKelvin, 6);
    }

    [Fact]
    public void StrikesUnderAMatureCellAsOftenAsItsFlashesSpreadOverItsRain()
    {
        ConvectiveCell cell = new(0, 0, 0, 0, 0, 5000, 12000, 1, 2, 3, 80, 0, 0, 0, 1, 10000, 0);

        Assert.Equal(0.763944, ConvectionHere.Of([cell], 0, 0, 1.5, 200).Flashes, 6);
        Assert.Equal(0, ConvectionHere.Of([cell], 0, 0, 2.5, 200).Flashes);
    }
}
