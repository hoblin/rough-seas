using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class AirTests
{
    private static Air Muggy() => new(celsius: 20, humidity: 0.012);

    [Fact]
    public void GivesUpNoMoreWaterThanItHolds()
    {
        var air = Muggy();

        Assert.Equal(0.005, air.Take(0.005), 9);
        Assert.Equal(0.007, air.Take(0.020), 9);
        Assert.Equal(0, air.Humidity, 9);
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
        air.Radiate(3);

        Assert.Equal(20, air.WarmCelsius, 9);
    }

    [Fact]
    public void WarmsAColdColumnUpToItselfBeforeItWarmsTheColumnAloft()
    {
        var air = new Air(celsius: -5, humidity: 0.002);
        air.MixWith(celsius: 3, humidity: 0.004, share: 1);
        air.WarmAbove(10);

        Assert.Equal(3, air.AboveCelsius, 9);
        Assert.Equal(2, air.AloftKelvin, 9);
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
