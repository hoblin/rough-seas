using RoughSeas.Climate;

namespace RoughSeas.Tests.Climate;

public class SeasonsTests
{
    private const double Northern = 0.5;
    private const double Southern = -0.5;
    private const double MidJanuary = 0.5 / 12;
    private const double Inland = 0;
    private const double OnTheSea = 1;

    private static readonly Seasons Seasons = new(ClimateFixtures.Config().Seasons);

    private static readonly double[] Year = Enumerable.Range(0, 3650).Select(day => day / 3650.0).ToArray();

    [Fact]
    public void GivesInlandAirVanillasSeasons()
    {
        Assert.Equal(-16.25, Seasons.Air(Northern, MidJanuary, null, Inland), 3);
    }

    [Fact]
    public void GivesTheSeasAirAMilderWinter()
    {
        Assert.Equal(-4.66, Seasons.Air(Northern, MidJanuary, null, OnTheSea), 2);
    }

    [Fact]
    public void GivesACoastAWinterBetweenTheLandsAndTheSeas()
    {
        Assert.Equal(-10.45, Seasons.Air(Northern, MidJanuary, null, 0.5), 2);
    }

    [Fact]
    public void CoolsTheSeaMostLateInWinter()
    {
        Assert.Equal(0.1259, Year.MinBy(yearRel => Seasons.Sea(Northern, yearRel, null)), 3);
    }

    [Fact]
    public void WarmsTheSeaMostLateInSummer()
    {
        Assert.Equal(0.6259, Year.MaxBy(yearRel => Seasons.Sea(Northern, yearRel, null)), 3);
    }

    [Fact]
    public void TurnsTheSeasonsSouthOfTheEquator()
    {
        Assert.Equal(0.6259, Year.MinBy(yearRel => Seasons.Sea(Southern, yearRel, null)), 3);
    }

    [Fact]
    public void LetsTheSeasAirFollowItsSeasonOverAColdSea()
    {
        Assert.Equal(-6.51, Seasons.Air(0.9, MidJanuary, null, OnTheSea), 2);
    }

    [Theory]
    [InlineData(Inland)]
    [InlineData(0.4)]
    [InlineData(OnTheSea)]
    public void KeepsThePlacesYearlyMean(double seaShare)
    {
        Assert.Equal(0, Year.Average(yearRel => Seasons.Air(Northern, yearRel, null, seaShare)), 6);
    }

    private const double LongestDay = 0.4726, ShortestDay = LongestDay + 0.5;
    private const double Noon = 0.5, Midnight = 0;
    private const double FarNorth = 0.9;

    private static Sunshine Sun(double latitude, double yearRel, double dayRel = Noon) => Seasons.Sun(latitude, yearRel, dayRel, null);

    [Fact]
    public void ShinesTheSunLongerAndHigherInSummerAndTheOtherWayRoundSouthOfTheEquator()
    {
        Assert.True(Sun(Northern, LongestDay).MeanWatts > Sun(Northern, ShortestDay).MeanWatts);
        Assert.True(Sun(Northern, LongestDay).DarkShare < Sun(Northern, ShortestDay).DarkShare);
        Assert.True(Sun(Southern, LongestDay).MeanWatts < Sun(Southern, ShortestDay).MeanWatts);
    }

    [Fact]
    public void KeepsTheSunUpOnTheLongestDayAt45DegreesAsLongAsTheAlmanacSays()
    {
        const double hoursPerDay = 24, almanacHours = 15.5;

        Assert.Equal(almanacHours, hoursPerDay * (1 - Sun(Northern, LongestDay).DarkShare), tolerance: 0.2);
    }

    [Fact]
    public void RaisesNoSunInThePolarNight()
    {
        Assert.Equal((0, 1), (Sun(FarNorth, ShortestDay).Watts, Sun(FarNorth, ShortestDay).DarkShare));
    }

    [Fact]
    public void ShinesTheSunHighestAtNoonAndNotAtMidnight()
    {
        const double midMorning = 0.4;

        Assert.True(Sun(Northern, LongestDay, Noon).Watts > Sun(Northern, LongestDay, midMorning).Watts);
        Assert.Equal(0, Sun(Northern, LongestDay, Midnight).Watts);
    }

    [Fact]
    public void HoldsAFixedSeasonsSwingWhereverTheCalendarStands()
    {
        Assert.Equal(Seasons.Air(Northern, 0.1, 0.6f, 0.5), Seasons.Air(Northern, 0.7, 0.6f, 0.5));
    }
}
