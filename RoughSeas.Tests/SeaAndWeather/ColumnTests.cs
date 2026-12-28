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
    public void HoldsTheTropicsNearlyNeutralToTheirOwnSeaAir()
    {
        Assert.InRange(Column.Lift(new(28, 0.018), new(28, 0.018), Sea, 28, new(28, 0.018), 1).Cape, 500, 2000);
    }

    [Fact]
    public void FindsNoBuoyancyInTheTropicsForAirDrierThanTheirSeaAir()
    {
        Assert.False(Column.Lift(new(28, 0.012), new(28, 0.012), Sea, 28, new(28, 0.018), 1).Deep);
    }

    [Fact]
    public void CoolsSaturatedAirThatKeepsItsWaterFrom27To3DegreesAsItRisesToHalfThePressure()
    {
        var total = Moisture.SaturatedRatio(300, 100000);
        var entropy = Moisture.SaturatedEntropy(300, total, 100000);

        Assert.Equal(2.69, Moisture.ReversibleKelvin(entropy, total, 50000, 280) - 273.15, 2);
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
