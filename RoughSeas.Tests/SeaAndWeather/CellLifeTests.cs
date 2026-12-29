using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class CellLifeTests
{
    /// <summary>How long single thunderstorm cells were seen to live (Byers and Braham's Thunderstorm Project).</summary>
    private const double ShortestSeenMinutes = 30, LongestSeenMinutes = 60;

    /// <summary>How fast gust fronts are observed to run (Stull, Practical Meteorology, 15.2.4).</summary>
    private const double SlowestSeenMps = 5, FastestSeenMps = 15;

    private const double MinutesPerHour = 60;
    private const double JustInside = 0.9, JustOutside = 1.1;
    private const double AMoment = 0.01;

    [Fact]
    public void LivesAsLongAsThunderstormCellsWereSeenTo()
    {
        var cell = MuggyAfternoon.Cell();

        Assert.InRange((cell.EndHours - cell.StartHours) * MinutesPerHour, ShortestSeenMinutes, LongestSeenMinutes);
    }

    [Fact]
    public void AdvancesItsGustFrontAsFastAsGustFrontsWereSeenTo()
    {
        Assert.InRange(MuggyAfternoon.Cell().StrongestGustMps, SlowestSeenMps, FastestSeenMps);
    }

    [Fact]
    public void SlowsItsGustFrontAsItSpreads()
    {
        var cell = MuggyAfternoon.Cell();

        Assert.True(cell.GustFrontMps(cell.CutHours) < cell.StrongestGustMps);
    }

    [Fact]
    public void BlowsItsOutflowAwayFromItsMiddleAndNothingAheadOfItsGustFront()
    {
        var cell = MuggyAfternoon.Cell();
        var front = cell.GustFrontMetres(cell.CutHours);

        Assert.True(cell.Outflow(eastMetres: front * JustInside, southMetres: 0, cell.CutHours).X > 0);
        Assert.Equal((0, 0), cell.Outflow(eastMetres: front * JustOutside, southMetres: 0, cell.CutHours));
    }

    [Fact]
    public void BringsColdAirBehindItsGustFrontAndNoneAheadOfIt()
    {
        var cell = MuggyAfternoon.Cell();
        var front = cell.GustFrontMetres(cell.CutHours);

        Assert.True(cell.Cooling(front * JustInside, cell.CutHours) > 0);
        Assert.Equal(0, cell.Cooling(front * JustOutside, cell.CutHours));
    }

    [Fact]
    public void BlowsAGustFrontFromAShowerInPolarAirToo()
    {
        Assert.True(PolarAirOverWarmSea.Cell().StrongestGustMps > 0);
    }

    [Fact]
    public void RainsLessAndLessOnceItsUpdraftIsCutOffUntilNothingFalls()
    {
        var cell = MuggyAfternoon.Cell();
        double UnderIt(double hours) => cell.RainMmPerHour(metres: 0, hours);

        Assert.True(UnderIt((cell.CutHours + cell.EndHours) / 2) < UnderIt(cell.CutHours - AMoment));
        Assert.Equal(0, UnderIt(cell.EndHours));
    }

    [Fact]
    public void StrikesMoreOftenOverLandThanOverTheSea()
    {
        var overWarmSea = MuggyAfternoon with { SeaShare = 1, WaterCelsius = 30 };

        Assert.True(MuggyAfternoon.Cell().FlashesPerMinute > overWarmSea.Cell().FlashesPerMinute);
    }

    [Fact]
    public void MovesWithTheWindOfTheLayerThatSteersIt()
    {
        const double steerMps = 10, sameInBlocksAnHour = 180;
        var cell = (MuggyAfternoon with { SteerMps = steerMps }).Cell();

        Assert.Equal((sameInBlocksAnHour, 0), (Math.Round(cell.VelocityX, digits: 6), cell.VelocityZ));
    }

    [Fact]
    public void GrowsIntoAThunderstormOnAMuggyAfternoon()
    {
        Assert.Equal(ConvectiveKind.Thunderstorm, MuggyAfternoon.Chain()!.Kind(Config));
    }

    [Fact]
    public void GrowsNothingInDryAirOrUnderAColumnWarmerThanTheAir()
    {
        Assert.Null(DesertAfternoon.Chain());
        Assert.Null((MuggyAfternoon with { AboveCelsius = 30 }).Chain());
    }

    [Fact]
    public void HostsMoreStormsUnderAColderColumnAndFewerUnderOneStormsHaveWarmed()
    {
        Assert.True((MuggyAfternoon with { AboveCelsius = 18 }).Hosts() > MuggyAfternoon.Hosts());
        Assert.True((MuggyAfternoon with { AloftKelvin = 3 }).Hosts() < MuggyAfternoon.Hosts());
    }

    [Fact]
    public void GrowsOnlyTheSeedsWhoseDrawFallsWithinWhatTheSquareHosts()
    {
        var hosts = MuggyAfternoon.Hosts();

        Assert.NotNull(MuggyAfternoon.Chain(renewal: hosts * JustInside));
        Assert.Null(MuggyAfternoon.Chain(renewal: hosts * JustOutside));
    }

    [Fact]
    public void GrowsAChainOfManyCellsMoreRarelyThanItsFirstCellAlone()
    {
        const double likelyDraw = 0.9;

        Assert.True(MuggyAfternoon.Chain()!.Cells.Length > 1);
        Assert.Null(MuggyAfternoon.Chain(kept: likelyDraw));
    }

    [Fact]
    public void SetsOffADaughterAtItsGustFrontDownwindAsItIsCutOff()
    {
        var cells = MuggyAfternoon.Chain()!.Cells;
        var (mother, daughter) = (cells[0], cells[1]);

        Assert.Equal(mother.CutHours, daughter.StartHours);
        Assert.True(daughter.X > mother.At(mother.CutHours).X);
    }

    [Fact]
    public void KeepsSettingOffDaughtersInAFastWind()
    {
        const double galeAloftMps = 20;

        Assert.True((MuggyAfternoon with { SteerMps = galeAloftMps }).Chain()!.Cells.Length > 1);
    }

    [Fact]
    public void IsAThunderstormIfItStrikesASquallIfItBlowsLikeOneAndElseAShower()
    {
        const double squallMps = 10, breezeMps = 5, onceAMinute = 1;
        static ConvectiveKind Kind(ConvectiveCell cell) => new CellChain((0, 0, 0, 0), BornHours: 0, [cell]).Kind(Config);

        Assert.Equal(ConvectiveKind.Thunderstorm, Kind(StormCells.Cell(gustMps: squallMps, strikesPerMinute: onceAMinute)));
        Assert.Equal(ConvectiveKind.Squall, Kind(StormCells.Cell(gustMps: squallMps)));
        Assert.Equal(ConvectiveKind.Shower, Kind(StormCells.Cell(gustMps: breezeMps)));
    }

    [Fact]
    public void LivesNoLongerThanStormsAreFollowed()
    {
        Assert.True(MuggyAfternoon.Chain()!.DiesHours <= Config.LongestLifeHours);
    }
}
