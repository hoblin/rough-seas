using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectiveCellsTests
{
    private const double X = 5000, Z = 7000, Hours = 30.5, Range = 1000;
    private const double WhileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;

    /// <summary>A day whose storms have already warmed the column, so few seeds grow.</summary>
    private static readonly ConvectionPlace Settled = MuggyAfternoon with { AloftKelvin = 3 };

    private static (double X, double Z) UnderARainingCell(ConvectiveCells cells)
    {
        var cell = cells.Alive(X, Z, Hours, Range).SelectMany(chain => chain.Cells).First(cell => cell.RainMmPerHour(metres: 0, Hours) > 0);
        return cell.At(Hours);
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
        const double aFewChunksOff = 600;
        var (x, z) = UnderARainingCell(Settled.Cells());
        var neighbourFirst = Settled.Cells();
        neighbourFirst.At(x + aFewChunksOff, z - aFewChunksOff, Hours);

        var alone = Settled.Cells().At(x, z, Hours);

        Assert.True(alone.RainMmPerHour > 0);
        Assert.Equal(alone, neighbourFirst.At(x, z, Hours));
    }

    [Fact]
    public void FindsAChainInAFastWindWhereItHasTravelled()
    {
        const double galeAloftMps = 20, later = Hours + 2, rightThere = 10;
        var windy = Settled with { SteerMps = galeAloftMps };
        var chain = windy.Cells().Alive(X, Z, Hours, Range).First(chain => chain.DiesHours > later);
        var (laterX, laterZ) = chain.Cells.First(cell => cell.IsAlive(later)).At(later);

        Assert.Contains(chain.Key, windy.Cells().Alive(laterX, laterZ, later, rightThere).Select(found => found.Key));
    }

    [Fact]
    public void AddsTheRainOfCellsSideBySideAndFeelsTheColdestChill()
    {
        const double blocksApart = 10, between = 5, metres = between * Fixtures.BlockMetres;
        var west = StormCells.Cell(gustMps: 10, chillKelvin: 6);
        var east = StormCells.Cell(x: blocksApart, gustMps: 10, chillKelvin: 4);

        var here = ConvectionHere.Of([west, east], between, z: 0, WhileRaining, Fixtures.BlockMetres);

        Assert.Equal(west.RainMmPerHour(metres, WhileRaining) + east.RainMmPerHour(metres, WhileRaining), here.RainMmPerHour, precision: 9);
        Assert.Equal(west.Cooling(metres, WhileRaining), here.CoolingKelvin);
    }

    [Fact]
    public void StillsTheWindHalfwayBetweenTwoEqualOutflows()
    {
        const double blocksApart = 10;
        var here = ConvectionHere.Of([StormCells.Cell(gustMps: 10), StormCells.Cell(x: blocksApart, gustMps: 10)], blocksApart / 2, z: 0, WhileRaining, Fixtures.BlockMetres);

        Assert.Equal(0, here.GustX, precision: 9);
    }

    [Fact]
    public void StrikesUnderACellUntilItsUpdraftIsCutOff()
    {
        var cell = StormCells.Cell(strikesPerMinute: 1);
        double Strikes(double hours) => ConvectionHere.Of([cell], x: 0, z: 0, hours, Fixtures.BlockMetres).Flashes;

        Assert.True(Strikes(WhileRaining) > 0);
        Assert.Equal(0, Strikes((StormCells.CutAt + StormCells.EndsAt) / 2));
    }
}
