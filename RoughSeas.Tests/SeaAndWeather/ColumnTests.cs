using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class ColumnTests
{
    private const double Sea = ConvectionPlace.Sea;

    private static readonly Column Column = ConvectionPlace.Overhead;

    [Fact]
    public void SaturatesAirAtTwentyDegreesWithFourteenAndAHalfGramsOfVapourAKilogram()
    {
        Assert.Equal(0.0145, Moisture.Saturation(20, Sea), 4);
    }

    [Fact]
    public void FindsAThunderstormsBuoyancyInWarmHumidAirUnderTheStandardColumn()
    {
        var sounding = Column.Lift(new(28, 0.014), new(28, 0.014), Sea, 23, new(23, 0.014), 0);

        Assert.InRange(sounding.LclMetres, 1000, 1150);
        Assert.InRange(sounding.Cape, 2000, 3200);
        Assert.InRange(sounding.ElMetres, 10000, 12000);
    }

    [Fact]
    public void FindsNoBuoyancyInTheTropicsForAirNoWarmerOrDamperThanTheBoundaryLayersOwn()
    {
        Assert.False(Column.Lift(new(28, 0.020), new(28, 0.020), Sea, 28, new(28, 0.020), 1).Deep);
    }

    [Fact]
    public void FindsBuoyancyInTheTropicsForSurfaceAirOverWaterWarmerThanTheAir()
    {
        Assert.InRange(Column.Lift(new(30, 0.020), new(30, 0.020), Sea, 28, new(28, 0.020), 1).Cape, 200, 2500);
    }

    [Fact]
    public void FindsNoBuoyancyInHalfSaturatedAirNoWarmerThanTheColumn()
    {
        Assert.False(Column.Lift(new(25, 0.010), new(25, 0.010), Sea, 25, new(25, 0.010), 0).Deep);
    }

    [Fact]
    public void SinksDryAirToItsWetBulbTemperature()
    {
        Assert.InRange(Column.Lift(new(35, 0.006), new(35, 0.006), Sea, 28, new(28, 0.006), 0).WetBulbCelsius, 17, 19.5);
    }
}
