using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectiveStormTests
{
    private const double GustsMeetBlocks = 100, RainsTouchBlocks = 30, FarApartBlocks = 2000;
    private const double SquallMps = 10, BreezeMps = 5;
    private const double DrizzleMmPerHour = 10;
    private const double GaugeError = 0.03;
    private const double WhileRaining = (StormCells.RainsFrom + StormCells.CutAt) / 2;

    private static ConvectiveStorm Alone(double x = 0, double peakMmPerHour = StormCells.DownpourMmPerHour) =>
        StormCells.Storm(StormCells.Cell(x, peakMmPerHour: peakMmPerHour, gustMps: SquallMps));

    /// <summary>All the water some storms bring down, mm times square blocks, gauged on a grid over all the ground they rain on.</summary>
    private static double Gauged(params ConvectiveStorm[] storms)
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
    public void LetsItsLightRainFallFromACloudThinnerThanItsDownpoursAsItsRainIsLighter()
    {
        var grown = Alone().Absorb(Alone(x: GustsMeetBlocks));

        Assert.InRange(grown.Light!.CloudKgPerSquareMetre, double.Epsilon, StormCells.CloudKgPerSquareMetre);
        var sheet = StormsNear.Of([grown]).CloudAt(grown.Light.X, grown.Light.Z, WhileRaining, Fixtures.BlockMetres);
        Assert.Equal(grown.Light.CloudKgPerSquareMetre, sheet.SheetKgPerSquareMetre);
    }

    [Fact]
    public void MeetsAStormItsGustFrontRunsIntoAndNoneFartherOff()
    {
        Assert.True(Alone().Meets(Alone(x: GustsMeetBlocks)));
        Assert.False(Alone().Meets(Alone(x: FarApartBlocks)));
    }

    [Fact]
    public void MeetsAStormStillGrowingWhereItsGustFrontReachesIt()
    {
        const double hoursLater = 1.5;
        var growing = StormCells.Cell(x: RainsTouchBlocks, gustMps: SquallMps);
        growing = growing with
        {
            StartHours = growing.StartHours + hoursLater, RainHours = growing.RainHours + 2 * hoursLater, CutHours = growing.CutHours + 2 * hoursLater, EndHours = growing.EndHours + 2 * hoursLater
        };

        Assert.True(growing.RainHours > StormCells.EndsAt);
        Assert.True(Alone().Meets(StormCells.Storm(growing)));
        Assert.False(Alone().Meets(StormCells.Storm(growing with { X = FarApartBlocks })));
    }

    [Fact]
    public void MeetsAStormUnderItsLightRainThoughNoGustsReachIt()
    {
        var wide = Alone().Absorb(Alone(x: GustsMeetBlocks));
        var middle = (wide.Light!.StartHours + wide.Light.EndHours) / 2;
        var edge = wide.Light.At(middle).X - wide.Light.RadiusMetres(middle) / Fixtures.BlockMetres;
        static ConvectiveStorm Calm(double x) => StormCells.Storm(StormCells.Cell(x));

        Assert.True(wide.Meets(Calm(edge)));
        Assert.False(wide.Meets(Calm(-FarApartBlocks)));
    }

    [Fact]
    public void TakesInAWholeRowOfStormsAndLeavesTheOneOutOfReach()
    {
        var farOff = Alone(x: FarApartBlocks);
        List<ConvectiveStorm> around = [Alone(x: GustsMeetBlocks), Alone(x: 2 * GustsMeetBlocks), Alone(x: 3 * GustsMeetBlocks), farOff];

        var grown = Alone().Gather(around);

        Assert.Equal(4, grown.CellCount);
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
        var late = StormCells.Storm(StormCells.Cell(x: RainsTouchBlocks, gustMps: SquallMps) with { CutHours = StormCells.CutAt + 0.5, EndHours = StormCells.EndsAt + 0.5 });

        AssertSameWater(Gauged(early, late), Gauged(early.Absorb(late)));
    }

    [Fact]
    public void RainsLightlyBetweenItsDownpours()
    {
        const double between = GustsMeetBlocks / 2;
        var apart = new[] { Alone(), Alone(x: GustsMeetBlocks) };
        double Rain(double x, params ConvectiveStorm[] storms) => StormsNear.Of(storms).At(x, z: 0, WhileRaining, Fixtures.BlockMetres).RainMmPerHour;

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
    public void RainsHarderRatherThanWiderThanSuchRainIsOnceItHasWaterForMore()
    {
        var law = Fixtures.Config().Convection.Merging;
        const double metresPerKm = 1000, flooding = 50 * StormCells.DownpourMmPerHour;
        var light = Alone(peakMmPerHour: flooding).Absorb(Alone(x: GustsMeetBlocks, peakMmPerHour: flooding)).Light!;

        Assert.Equal(law.WidestKm, 2 * light.WidestRadiusMetres / metresPerKm, precision: 9);
        Assert.True(light.MmPerHour > law.LightMmPerHour);
    }

    [Fact]
    public void BlowsHarderThanEitherOnceTwoDownburstsFeedOneGustFront()
    {
        var one = Alone().Absorb(Alone(x: RainsTouchBlocks)).Downpours.Single();

        Assert.True(one.StrongestGustMps > SquallMps);
    }

    [Fact]
    public void IsAThunderstormIfItStrikesASquallIfItBlowsLikeOneAndElseAShower()
    {
        static ConvectiveKind Kind(ConvectiveCell cell) => StormCells.Storm(cell).Kind;

        Assert.Equal(ConvectiveKind.Thunderstorm, Kind(StormCells.Cell(gustMps: SquallMps, strikesPerMinute: 1)));
        Assert.Equal(ConvectiveKind.Squall, Kind(StormCells.Cell(gustMps: SquallMps)));
        Assert.Equal(ConvectiveKind.Shower, Kind(StormCells.Cell(gustMps: BreezeMps)));
    }

    [Fact]
    public void StrikesAsManyTimesAsTheDownpoursItIsGrownOf()
    {
        static ConvectiveStorm Thunder(double x) => StormCells.Storm(StormCells.Cell(x, gustMps: SquallMps, strikesPerMinute: 1));
        static double Strikes(ConvectiveStorm storm) => storm.Downpours.Sum(cell => cell.Strikes);

        Assert.Equal(2 * Strikes(Thunder(x: 0)), Strikes(Thunder(x: 0).Absorb(Thunder(x: RainsTouchBlocks))), precision: 9);
    }

    [Fact]
    public void CarriesItsLightRainAlongWithItsDownpours()
    {
        const double blocksAnHour = 150;
        static ConvectiveStorm Going(double x) => StormCells.Storm(StormCells.Cell(x, gustMps: SquallMps) with { VelocityX = blocksAnHour });
        var light = Going(x: 0).Absorb(Going(x: GustsMeetBlocks)).Light!;

        Assert.Equal(blocksAnHour, light.At(light.StartHours + 1).X - light.At(light.StartHours).X, precision: 9);
    }

    [Fact]
    public void ChillsAsColdAsTheColdestOfTheDownpoursItIsGrownOf()
    {
        const double mild = 4, cold = 6;
        static ConvectiveStorm Chilly(double x, double kelvin) => StormCells.Storm(StormCells.Cell(x, gustMps: SquallMps, chillKelvin: kelvin));

        Assert.Equal(cold, Chilly(x: 0, mild).Absorb(Chilly(x: RainsTouchBlocks, cold)).Downpours.Single().ColdKelvin);
    }
}
