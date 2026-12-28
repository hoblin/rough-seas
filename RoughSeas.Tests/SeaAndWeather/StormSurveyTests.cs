using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class StormSurveyTests
{
    private static Low Storm(int key) => new()
    {
        Key = (key, 0, 0), BornHours = 0, StepHours = 3, BroadMetres = 300000, TightMetres = 40000, Holland = Fixtures.Config().Lows.Holland,
        Track = [new LowState(0, 0, 2000, 0, 0), new LowState(0, 0, 2000, 0, 0)]
    };

    private static readonly Low Gale = Storm(1);
    private static readonly Low Hurricane = Storm(2);

    private readonly StormSurvey survey = new([new("hurricane", Hurricane, 40, 5, 1), new("gale", Gale, 10, 5, 1), new("gale", Gale, 12, 10, 1)], 0, 100);

    [Fact]
    public void CountsTheHoursAStormStandsOverTheSquareOnceWhereTwoOverlap()
    {
        Assert.Equal(17, survey.CoveredHours, precision: 9);
    }

    [Fact]
    public void FindsTheLongestCalmUpToTheEndOfTheWindow()
    {
        Assert.Equal(55, survey.LongestCalmHours, precision: 9);
    }

    [Fact]
    public void ListsThePassesInOrderOfArrivalAndCountsThemByName()
    {
        Assert.Equal([10, 12, 40], survey.Passes.Select(pass => pass.FromHours));
        Assert.Equal([("gale", 2), ("hurricane", 1)], survey.ByType);
    }

    [Fact]
    public void CallsTheWholeWindowCalmWithoutAStorm()
    {
        var calm = new StormSurvey([], 0, 100);

        Assert.Equal(0, calm.CoveredHours);
        Assert.Equal(100, calm.LongestCalmHours);
    }

    [Fact]
    public void JoinsTheHoursOneStormStandsOverAPlaceIntoOnePass()
    {
        var passes = StormSurvey.Over(0, 10, 1, hours => hours is >= 2 and < 6 ? new WindSample(0, 0, 0.5, Gale, "gale", 0) : default, _ => 0).ToArray();

        Assert.Equal([(2.0, 4.0)], passes.Select(pass => (pass.FromHours, pass.Hours)));
    }

    [Fact]
    public void NamesAPassByTheStrongestItBlewThere()
    {
        var passes = StormSurvey.Over(0, 4, 1, hours => new WindSample(0, 0, 1, Gale, hours < 2 ? "gale" : "hurricane", 0), code => code == "hurricane" ? 2 : 1).ToArray();

        Assert.Equal("hurricane", Assert.Single(passes).Code);
    }
}
