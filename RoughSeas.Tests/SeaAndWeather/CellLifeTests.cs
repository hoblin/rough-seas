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
    public void GrowsNothingInDryAirOrUnderAColumnWarmerThanTheAir()
    {
        Assert.Null(DesertAfternoon.Grown());
        Assert.Null((MuggyAfternoon with { AboveCelsius = 30 }).Grown());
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

        Assert.NotNull(MuggyAfternoon.Grown(renewal: hosts * JustInside));
        Assert.Null(MuggyAfternoon.Grown(renewal: hosts * JustOutside));
    }
}
