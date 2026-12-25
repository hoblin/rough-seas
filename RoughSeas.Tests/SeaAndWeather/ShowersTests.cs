using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;

using RoughSeas.Tests.Climate;

namespace RoughSeas.Tests.SeaAndWeather;

public class ShowersTests
{
    private const long Seed = 1234;
    private const double Raining = 0.5;

    private readonly WorldClimate climate = ClimateFixtures.Climate(Seed);

    private Showers Showers() => new(Seed, Fixtures.Config().Showers, climate);

    private (double X, double Z)[] PlacesOf(double driest, double wettest)
    {
        var places = Enumerable.Range(0, 20000)
            .Select(i => (X: 300000.0 + i * 37.3 % 400000, Z: 300000.0 + i * 911.7 % 400000))
            .Where(place => climate.At(place.X, place.Z).Rainfall is var rainfall && rainfall >= driest && rainfall <= wettest)
            .Take(100)
            .ToArray();
        Assert.True(places.Length == 100, "the world holds too few places of that climate");
        return places;
    }

    private double ShareOfRainyHours(double driest, double wettest)
    {
        var showers = Showers();
        return PlacesOf(driest, wettest).Average(place => Enumerable.Range(0, 300).Count(hour => showers.CloudnessAt(place.X, place.Z, hour * 3.1) > Raining) / 300.0);
    }

    [Fact]
    public void StaysOverAPlaceForOneAndAHalfToThreeHours()
    {
        const double step = 0.1;
        var showers = Showers();
        var lengths = PlacesOf(0.48, 0.52).SelectMany(place =>
        {
            var runs = new List<double>();
            var run = 0.0;
            for (var hours = 0.0; hours < 500; hours += step)
            {
                if (showers.CloudnessAt(place.X, place.Z, hours) > Raining) run += step;
                else if (run > 0)
                {
                    runs.Add(run);
                    run = 0;
                }
            }
            return runs;
        }).ToArray();

        Assert.InRange(lengths.Average(), 1.5, 3);
    }

    [Fact]
    public void RainsATenthOfTheHoursInAnOrdinaryClimate()
    {
        Assert.InRange(ShareOfRainyHours(0.48, 0.52), 0.08, 0.12);
    }

    [Fact]
    public void RainsSeldomAtTheDesertsEdge()
    {
        Assert.InRange(ShareOfRainyHours(0.23, 0.27), 0.025, 0.055);
    }

    [Fact]
    public void RainsNearlyAThirdOfTheHoursWhereRainforestGrows()
    {
        Assert.InRange(ShareOfRainyHours(0.75, 1), 0.26, 0.34);
    }
}
