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
    public void GrowsTheSameStormsWhicheverPlaceAsksFirst()
    {
        const double neighbourOff = 900;
        var (alone, afterItsNeighbours) = (Settled.Cells(), Settled.Cells());
        foreach (var hours in new[] { Hours + 1, Hours - 1 })
        foreach (var off in new[] { neighbourOff, -neighbourOff })
        {
            afterItsNeighbours.At(X + off, Z - off, hours);
        }
        double[] Rain(ConvectiveCells cells) => [.. Enumerable.Range(0, 400).Select(i => cells.At(X + i % 20 * 25, Z + i / 20 * 25, Hours).RainMmPerHour)];

        Assert.Contains(Rain(alone), rain => rain > 0);
        Assert.Equal(Rain(alone), Rain(afterItsNeighbours));
    }

    [Fact]
    public void FindsAStormInAFastWindFarDownwindOfWhereItWasBorn()
    {
        const double jetMps = 60, rightThere = 10;
        var jet = Settled with { SteerMps = jetMps };
        var old = jet.Cells().Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).Where(cell => cell.IsAlive(Hours)).MinBy(cell => cell.StartHours)!;
        var (x, z) = old.At(Hours);

        Assert.Contains(jet.Cells().Alive(x, z, Hours, rightThere), storm => storm.Downpours.Contains(old));
    }

    [Fact]
    public void RainsOnAPlaceUnderAStormAndNotOnOneNoStormReaches()
    {
        var (x, z) = UnderARainingCell(Settled.Cells());

        Assert.True(Settled.Cells().At(x, z, Hours).RainMmPerHour > 0);
        Assert.Equal(0, DesertAfternoon.Cells().At(x, z, Hours).RainMmPerHour);
    }

    [Fact]
    public void FindsTheStormsThatCrossARegionInItsHoursAndNoneThatDont()
    {
        const double justAround = 1, longAfter = 5;
        var cells = Settled.Cells();
        var (x, z) = UnderARainingCell(cells);
        var storm = cells.Alive(x, z, Hours, Range).First(storm => storm.Downpours.Any(cell => cell.IsAlive(Hours) && cell.At(Hours) == (x, z)));

        Assert.Contains(storm, cells.Reaching(x - justAround, z - justAround, x + justAround, z + justAround, Hours, Hours));
        Assert.DoesNotContain(storm, cells.Reaching(x - justAround, z - justAround, x + justAround, z + justAround, Hours + longAfter, Hours + longAfter));
    }

    [Fact]
    public void GrowsMoreStormsWhereTheAirFeedsMore()
    {
        static double Rains(ConvectionPlace place) => place.Cells().Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).Sum(cell => cell.Water);

        Assert.True(Rains(MuggyAfternoon with { AboveCelsius = 18 }) > Rains(MuggyAfternoon));
        Assert.True(Rains(MuggyAfternoon) > Rains(Settled));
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
        double Strikes(double hours) => new StormsNear([cell], Light: []).At(x: 0, z: 0, hours, Fixtures.BlockMetres).Strikes;

        const double squareKm = 25 * Math.PI, strikesAnHour = 60;

        Assert.Equal(strikesAnHour / squareKm, Strikes(WhileRaining), precision: 9);
        Assert.Equal(0, Strikes((StormCells.CutAt + StormCells.EndsAt) / 2));
    }
}
