using RoughSeas.Climate;

namespace RoughSeas.Tests.Climate;

public class SeasonsTests
{
    private const double Northern = 0.5;
    private const double Southern = -0.5;
    private const double MidJanuary = 0.5 / 12;
    private const double Inland = 0;
    private const double OnTheSea = 1;
    private const double TemperateCelsius = 10;

    private static readonly Seasons Seasons = new(ClimateFixtures.Config().Seasons);

    private static readonly double[] Year = Enumerable.Range(0, 3650).Select(day => day / 3650.0).ToArray();

    [Fact]
    public void GivesInlandAirVanillasSeasons()
    {
        Assert.Equal(-16.25, Seasons.Air(Northern, MidJanuary, null, Inland, TemperateCelsius), 3);
    }

    [Fact]
    public void GivesTheSeasAirAMilderWinter()
    {
        Assert.Equal(-4.66, Seasons.Air(Northern, MidJanuary, null, OnTheSea, TemperateCelsius), 2);
    }

    [Fact]
    public void GivesACoastAWinterBetweenTheLandsAndTheSeas()
    {
        Assert.Equal(-10.45, Seasons.Air(Northern, MidJanuary, null, 0.5, TemperateCelsius), 2);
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
    public void KeepsTheOpenSeasAirNoColderThanItsWater()
    {
        Assert.Equal(18.2, Seasons.Air(0.9, MidJanuary, null, OnTheSea, -20), 3);
    }

    [Theory]
    [InlineData(Inland)]
    [InlineData(0.4)]
    [InlineData(OnTheSea)]
    public void KeepsThePlacesYearlyMean(double seaShare)
    {
        Assert.Equal(0, Year.Average(yearRel => Seasons.Air(Northern, yearRel, null, seaShare, TemperateCelsius)), 6);
    }

    [Fact]
    public void HoldsAFixedSeasonsSwingWhereverTheCalendarStands()
    {
        Assert.Equal(Seasons.Air(Northern, 0.1, 0.6f, 0.5, TemperateCelsius), Seasons.Air(Northern, 0.7, 0.6f, 0.5, TemperateCelsius));
    }
}
