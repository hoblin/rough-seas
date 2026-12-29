using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class StormTests
{
    /// <summary>Two storms whose gust fronts meet though their rains don't, whose rains overlap, and that never meet.</summary>
    private const double GustsMeetBlocks = 100, RainsTouchBlocks = 30, FarApartBlocks = 2000;
    private const double SquallMps = 10, BreezeMps = 5;
    private const double DrizzleMmPerHour = 10;
    private const double GaugeError = 0.03;
    private const double WhileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;

    private static Storm Alone(double x = 0, double peakMmPerHour = StormCells.DownpourMmPerHour) =>
        StormCells.Storm(StormCells.Cell(x, peakMmPerHour: peakMmPerHour, gustMps: SquallMps), seed: (int)x);

    /// <summary>All the water some storms bring down, mm times square blocks, gauged on a grid over all the ground they rain on.</summary>
    private static double Gauged(params Storm[] storms)
    {
        const double reachBlocks = 700, gridBlocks = 10, stepHours = 0.05;
        var near = StormsNear.Of(storms);
        var fallen = 0.0;
        for (var hours = storms.Min(storm => storm.BornHours); hours < storms.Max(storm => storm.DiesHours); hours += stepHours)
        for (var x = -reachBlocks; x <= reachBlocks; x += gridBlocks)
        for (var z = -reachBlocks; z <= reachBlocks; z += gridBlocks)
        {
            fallen += near.At(x, z, hours, Fixtures.BlockMetres).RainMmPerHour * stepHours * gridBlocks * gridBlocks;
        }
        return fallen;
    }

    private static void AssertSameWater(double expected, double actual) => Assert.InRange(actual / expected, 1 - GaugeError, 1 + GaugeError);

    [Fact]
    public void MeetsAStormItsGustFrontRunsIntoAndNoneFartherOff()
    {
        Assert.True(Alone().Meets(Alone(x: GustsMeetBlocks)));
        Assert.False(Alone().Meets(Alone(x: FarApartBlocks)));
    }

    [Fact]
    public void MeetsAStormUnderItsLightRainThoughNoGustsReachIt()
    {
        var wide = Alone().Absorb(Alone(x: GustsMeetBlocks));
        var middle = (wide.Light!.StartHours + wide.Light.EndHours) / 2;
        var edge = wide.Light.At(middle).X - wide.Light.RadiusMetres(middle) / Fixtures.BlockMetres;
        static Storm Calm(double x) => StormCells.Storm(StormCells.Cell(x), seed: (int)x);

        Assert.True(wide.Meets(Calm(edge)));
        Assert.False(wide.Meets(Calm(-FarApartBlocks)));
    }

    [Fact]
    public void TakesInAWholeRowOfStormsAndLeavesTheOneOutOfReach()
    {
        var farOff = Alone(x: FarApartBlocks);
        List<Storm> around = [Alone(x: GustsMeetBlocks), Alone(x: 2 * GustsMeetBlocks), Alone(x: 3 * GustsMeetBlocks), farOff];

        var grown = Alone().Gather(around);

        Assert.Equal(4, grown.Seeds.Length);
        Assert.Equal([farOff], around);
    }

    [Fact]
    public void RainsAllTheWaterOfBothOnceItHasTakenAnotherIn()
    {
        var (one, other) = (Alone(), Alone(x: GustsMeetBlocks));

        AssertSameWater(Gauged(one, other), Gauged(one.Absorb(other)));
    }

    [Fact]
    public void LosesNoWaterWhenDownpoursOfDifferentHoursBecomeOne()
    {
        var early = Alone(x: 0);
        var late = StormCells.Storm(StormCells.Cell(x: RainsTouchBlocks, gustMps: SquallMps) with { CutHours = StormCells.CutAt + 0.5, EndHours = StormCells.EndsAt + 0.5 }, seed: 1);

        AssertSameWater(Gauged(early, late), Gauged(early.Absorb(late)));
    }

    [Fact]
    public void RainsLightlyBetweenItsDownpours()
    {
        const double between = GustsMeetBlocks / 2;
        const double whileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;
        var apart = new[] { Alone(), Alone(x: GustsMeetBlocks) };
        double Rain(double x, params Storm[] storms) => StormsNear.Of(storms).At(x, z: 0, whileRaining, Fixtures.BlockMetres).RainMmPerHour;

        Assert.True(Rain(between, apart[0].Absorb(apart[1])) > Rain(between, apart));
        Assert.True(Rain(between, apart[0].Absorb(apart[1])) < Rain(0, apart[0].Absorb(apart[1])));
    }

    [Fact]
    public void MakesOneDownpourOfTwoAlikeThatTouch()
    {
        Assert.Single(Alone().Absorb(Alone(x: RainsTouchBlocks)).Downpours);
    }

    [Fact]
    public void KeepsAHardDownpourWholeAmongLightOnes()
    {
        Assert.Equal(2, Alone().Absorb(Alone(x: RainsTouchBlocks, peakMmPerHour: DrizzleMmPerHour)).Downpours.Length);
    }

    [Fact]
    public void GrowsNoWiderThanAStormGrows()
    {
        var blocksAcross = Fixtures.Config().Convection.Merging.WidestKm * 1000 / Fixtures.BlockMetres;
        var grown = Alone();
        for (var x = GustsMeetBlocks; x <= blocksAcross; x += GustsMeetBlocks) grown = grown.Absorb(Alone(x));

        Assert.False(grown.Meets(Alone(x: blocksAcross + GustsMeetBlocks)));
    }

    [Fact]
    public void IsAThunderstormIfItStrikesASquallIfItBlowsLikeOneAndElseAShower()
    {
        static ConvectiveKind Kind(ConvectiveCell cell) => StormCells.Storm(cell).Kind(Fixtures.Config().Convection);

        Assert.Equal(ConvectiveKind.Thunderstorm, Kind(StormCells.Cell(gustMps: SquallMps, strikesPerMinute: 1)));
        Assert.Equal(ConvectiveKind.Squall, Kind(StormCells.Cell(gustMps: SquallMps)));
        Assert.Equal(ConvectiveKind.Shower, Kind(StormCells.Cell(gustMps: BreezeMps)));
    }
}
