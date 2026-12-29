using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class WindSampleTests
{
    [Fact]
    public void CountsAWindFromTheSideOnlyByItsPartAlongAGustAndOneAgainstItNotAtAll()
    {
        static WindSample Wind(double eastMps, double southMps) => new(eastMps, southMps, Presence: 0, Storm: null, StormCode: null, Pascals: 0);
        var southwardGust = Wind(eastMps: 0, southMps: 10);

        Assert.Equal(6, Wind(eastMps: 8, southMps: 6).AlongMps(southwardGust), precision: 9);
        Assert.Equal(0, Wind(eastMps: 0, southMps: -10).AlongMps(southwardGust));
    }
}
