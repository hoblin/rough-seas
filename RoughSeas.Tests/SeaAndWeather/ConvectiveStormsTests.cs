using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectiveStormsTests
{
    private const double X = 5000, Z = 7000, Hours = 30.5, Range = 1000;
    private const double WhileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;

    /// <summary>A day whose storms have already warmed the column, so few seeds grow.</summary>
    private static readonly ConvectionPlace Settled = MuggyAfternoon with { AloftKelvin = 3 };

    private static ConvectionHere Under(ConvectiveCell[] downpours, double x) => new StormsNear(downpours, Light: []).At(x, z: 0, WhileRaining, Fixtures.BlockMetres);

    private static (double X, double Z) UnderARainingCell(ConvectiveStorms storms)
    {
        var cell = storms.Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).First(cell => cell.RainMmPerHour(metres: 0, Hours) > 0);
        return cell.At(Hours);
    }

    [Fact]
    public void GrowsTheSameStormsFromTheSameSeed()
    {
        static double Rains() => Settled.Storms().Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).Sum(cell => cell.Water);

        Assert.True(Rains() > 0);
        Assert.Equal(Rains(), Rains());
    }

    [Fact]
    public void GrowsTheSameStormsWhicheverPlaceAsksFirst()
    {
        const double neighbourOff = 900;
        var (alone, afterItsNeighbours) = (Settled.Storms(), Settled.Storms());
        foreach (var hours in new[] { Hours + 1, Hours - 1 })
        foreach (var off in new[] { neighbourOff, -neighbourOff })
        {
            afterItsNeighbours.At(X + off, Z - off, hours);
        }
        double[] Rain(ConvectiveStorms storms) => [.. Enumerable.Range(0, 400).Select(i => storms.At(X + i % 20 * 25, Z + i / 20 * 25, Hours).RainMmPerHour)];

        Assert.Contains(Rain(alone), rain => rain > 0);
        Assert.Equal(Rain(alone), Rain(afterItsNeighbours));
    }

    [Theory]
    [InlineData(60, 0)]
    [InlineData(-60, 0.01)]
    public void FindsAStormInAFastOrUnevenWindFarDownwindOfWhereItWasBorn(double steerMps, double fasterEachBlockSouth)
    {
        const double rightThere = 10, wide = 3000;
        var place = Settled with { SteerMps = steerMps, SteerMpsPerBlockSouth = fasterEachBlockSouth };
        var old = place.Storms().Alive(X, Z, Hours, wide).SelectMany(storm => storm.Downpours).Where(cell => cell.IsAlive(Hours)).ToArray();

        Assert.NotEmpty(old);
        Assert.All(old, cell =>
        {
            var (x, z) = cell.At(Hours);
            Assert.Contains(place.Storms().Alive(x, z, Hours, rightThere), storm => storm.Downpours.Contains(cell));
        });
    }

    [Fact]
    public void LetsStormsMeetAndGrowIntoOneWithLightRainRoundIt()
    {
        Assert.Contains(MuggyAfternoon.Storms().Alive(X, Z, Hours, Range), storm => storm.CellCount > 1 && storm.Light != null);
    }

    [Fact]
    public void RainsOnAPlaceUnderAStormAndNotOnOneNoStormReaches()
    {
        var (x, z) = UnderARainingCell(Settled.Storms());

        Assert.True(Settled.Storms().At(x, z, Hours).RainMmPerHour > 0);
        Assert.Equal(0, DesertAfternoon.Storms().At(x, z, Hours).RainMmPerHour);
    }

    [Fact]
    public void FindsTheStormsThatCrossARegionInItsHoursAndNoneThatDont()
    {
        const double justAround = 1, longAfter = 5;
        var storms = Settled.Storms();
        var (x, z) = UnderARainingCell(storms);
        var storm = storms.Alive(x, z, Hours, Range).First(storm => storm.Downpours.Any(cell => cell.IsAlive(Hours) && cell.At(Hours) == (x, z)));

        Assert.Contains(storm, storms.Reaching(x - justAround, z - justAround, x + justAround, z + justAround, Hours, Hours));
        Assert.DoesNotContain(storm, storms.Reaching(x - justAround, z - justAround, x + justAround, z + justAround, Hours + longAfter, Hours + longAfter));
    }

    [Fact]
    public void GrowsAsManyCellsOverAStretchOfSkyAsItsAirFeeds()
    {
        const double sideBlocks = 8000, hours = 10, edges = 0.25;
        var showery = PolarAirOverWarmSea with { SteerMps = 0 };
        var fuelAreas = Math.Pow(sideBlocks * Fixtures.BlockMetres, 2) / showery.Cell().FuelArea;
        var fed = showery.Food().StormsPerHour * hours * fuelAreas;

        var grown = showery.Storms().Reaching(X, Z, X + sideBlocks, Z + sideBlocks, Hours, Hours + hours).Sum(storm => storm.CellCount);

        Assert.InRange(grown / fed, 1 - edges, 1 + edges);
    }

    [Fact]
    public void GrowsMoreStormsWhereTheAirFeedsMore()
    {
        static double Rains(ConvectionPlace place) => place.Storms().Alive(X, Z, Hours, Range).SelectMany(storm => storm.Downpours).Sum(cell => cell.Water);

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
