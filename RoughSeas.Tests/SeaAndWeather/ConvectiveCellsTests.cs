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

        Assert.Equal(Settled.Cells().At(x, z, Hours), neighbourFirst.At(x, z, Hours));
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
        ConvectiveCell overhead = new(0, 0, 0, 0, 0, 5000, 12000, 1, 2, 3, 80, 170.99759466766969, 0, 6, 0, 10000, 0);
        var beside = overhead with { X = 10, PeakMmPerHour = 40, ColdKelvin = 4 };

        var here = ConvectionHere.Of([overhead, beside], 0, 0, 1, 200);

        Assert.Equal(114.0858, here.RainMmPerHour, 4);
        Assert.Equal(-4, here.GustX, 6);
        Assert.Equal(0, here.GustZ, 6);
        Assert.Equal(6, here.CoolingKelvin, 6);
    }
}
