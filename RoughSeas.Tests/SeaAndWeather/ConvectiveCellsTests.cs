using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectiveCellsTests
{
    private const double X = 5000, Z = 7000, Hours = 30.5, Range = 1000;
    private const double WhileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;

    /// <summary>A day whose storms have already warmed the column, so few seeds grow.</summary>
    private static readonly ConvectionPlace Settled = MuggyAfternoon with { AloftKelvin = 3 };

    private static ConvectionHere Under(ConvectiveCell[] downpours, double x) => new StormsNear(downpours, Light: []).At(x, z: 0, WhileRaining, Fixtures.BlockMetres);

    private static (double X, double Z) UnderARainingCell(ConvectiveCells cells)
    {
        var cell = cells.Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).First(cell => cell.RainMmPerHour(metres: 0, Hours) > 0);
        return cell.At(Hours);
    }

    [Fact]
    public void GrowsTheSameStormsFromTheSameSeed()
    {
        static double Rains() => Settled.Cells().Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).Sum(cell => cell.Water);

        Assert.True(Rains() > 0);
        Assert.Equal(Rains(), Rains());
    }

    [Fact]
    public void KeepsOneStormForAllWhoStandUnderIt()
    {
        const double aFewChunksOff = 60;
        var cells = Settled.Cells();
        var (x, z) = UnderARainingCell(cells);

        Assert.Same(cells.Alive(x, z, Hours, Range).First(), cells.Alive(x + aFewChunksOff, z, Hours, Range).First(storm => storm.Seeds.Contains(cells.Alive(x, z, Hours, Range).First().Seeds[0])));
    }

    [Fact]
    public void FindsAStormInAFastWindWhereItHasTravelled()
    {
        const double galeAloftMps = 20, later = Hours + 0.5, rightThere = 10;
        var cells = (Settled with { SteerMps = galeAloftMps }).Cells();
        var storm = cells.Alive(X, Z, Hours, Range).First(storm => storm.Downpours.Any(cell => cell.IsAlive(later)));
        var (laterX, laterZ) = storm.Downpours.First(cell => cell.IsAlive(later)).At(later);

        Assert.Contains(cells.Alive(laterX, laterZ, later, rightThere), found => found.Seeds.Contains(storm.Seeds[0]));
    }

    [Fact]
    public void AddsTheRainOfDownpoursSideBySideAndFeelsTheColdestChill()
    {
        const double blocksApart = 10, between = 5, metres = between * Fixtures.BlockMetres;
        var west = StormCells.Cell(gustMps: 10, chillKelvin: 6);
        var east = StormCells.Cell(x: blocksApart, gustMps: 10, chillKelvin: 4);

        var here = Under([west, east], between);

        Assert.Equal(west.RainMmPerHour(metres, WhileRaining) + east.RainMmPerHour(metres, WhileRaining), here.RainMmPerHour, precision: 9);
        Assert.Equal(west.Cooling(metres, WhileRaining), here.CoolingKelvin);
    }

    [Fact]
    public void StillsTheWindHalfwayBetweenTwoEqualOutflows()
    {
        const double blocksApart = 10;
        var here = Under([StormCells.Cell(gustMps: 10), StormCells.Cell(x: blocksApart, gustMps: 10)], blocksApart / 2);

        Assert.Equal(0, here.GustX, precision: 9);
    }

    [Fact]
    public void StrikesUnderACellUntilItsUpdraftIsCutOff()
    {
        var cell = StormCells.Cell(strikesPerMinute: 1);
        double Strikes(double hours) => new StormsNear([cell], Light: []).At(x: 0, z: 0, hours, Fixtures.BlockMetres).Flashes;

        Assert.True(Strikes(WhileRaining) > 0);
        Assert.Equal(0, Strikes((StormCells.CutAt + StormCells.EndsAt) / 2));
    }
}
