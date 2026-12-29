using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class AirTests
{
    private static Air Muggy() => new(celsius: 20, humidity: 0.012, humidityAbove: 0.018);

    [Fact]
    public void GivesUpNoMoreWaterThanItHolds()
    {
        var air = Muggy();

        Assert.Equal(0.005, air.Take(0.005), 9);
        Assert.Equal(0.007, air.Take(0.020), 9);
        Assert.Equal(0, air.Humidity, 9);
    }

    [Fact]
    public void KeepsTheWaterItMixesUpInTheColumnOverIt()
    {
        var air = Muggy();
        air.MixUp(0.004);

        Assert.Equal((0.008, 0.022), (Math.Round(air.Humidity, 9), Math.Round(air.HumidityAbove, 9)));
    }

    [Fact]
    public void GivesStormsWaterFromAllItsColumnByWhatEachPartHolds()
    {
        var air = Muggy();

        Assert.Equal(0.010, air.TakeFromAll(0.010), 9);
        Assert.Equal((0.008, 0.012), (Math.Round(air.Humidity, 9), Math.Round(air.HumidityAbove, 9)));
    }

    [Fact]
    public void KeepsTheDaysWarmthWhenTheGroundGrowsColderThanIt()
    {
        var air = Muggy();
        air.Stir(groundKelvin: 5, share: 1);
        air.Stir(groundKelvin: -3, share: 1);

        Assert.Equal(25, air.WarmCelsius, 9);
    }

    [Fact]
    public void RadiatesTheDaysWarmthAwayAndNoMore()
    {
        var air = Muggy();
        air.Stir(groundKelvin: 1, share: 1);
        air.Radiate(3, restsKelvin: 0);

        Assert.Equal(20, air.WarmCelsius, 9);
    }

    [Fact]
    public void WarmsTheColdFootOfTheColumnBeforeTheColumnAloft()
    {
        var air = Muggy();
        air.WarmAbove(10, footShortKelvin: 8);

        Assert.Equal(28, air.AboveCelsius, 9);
        Assert.Equal(2, air.AloftKelvin, 9);
    }

    [Fact]
    public void PutsALidOverItselfWhereTheColumnSinksAndRadiatesItAway()
    {
        var air = Muggy();
        const double lidKelvin = 4;
        air.MoveAbove(lidKelvin);
        var lid = air.AboveCelsius - air.Celsius;
        air.Radiate(lidKelvin * Column.MeanOfFoot, restsKelvin: 0);

        Assert.Equal(lidKelvin, lid, 9);
        Assert.Equal((20, 0), (Math.Round(air.AboveCelsius, 9), Math.Round(air.AloftKelvin, 9)));
    }

    [Fact]
    public void SinksBackToWhereItRoseFrom()
    {
        var air = Muggy();
        air.Lift(300);
        air.Lift(-500);

        Assert.Equal(0, air.LiftedMetres);
    }
}
