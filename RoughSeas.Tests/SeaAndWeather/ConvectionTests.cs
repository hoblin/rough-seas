using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectionTests
{
    [Fact]
    public void KicksAParcelByAKelvinWhereTheAirRisesACentimetreASecondFasterThanTheThreshold()
    {
        Assert.Equal(1, Config.Trigger.Kelvin(0.03, 2000), 2);
    }

    [Fact]
    public void HoldsAParcelBackWhereTheAirSinks()
    {
        Assert.Equal(-1.44, Config.Trigger.Kelvin(-0.02, 1000), 2);
    }

    [Fact]
    public void RebuildsNoFuelUnderAHighsSinkingAirAtNight()
    {
        var night = MuggyAfternoon with { Daytime = hours => 2 - 0.5 * hours, LiftMps = -0.02 };

        Assert.True(night.Convection().At(0, 0, 0).RebuildKelvinPerHour < 0);
    }

    [Fact]
    public void RebuildsFuelFasterAsTheDayHeatsTheLand()
    {
        var morning = MuggyAfternoon.Convection().At(0, 0, 0).RebuildKelvinPerHour;
        var evening = (MuggyAfternoon with { Daytime = hours => 5 - 0.5 * hours }).Convection().At(0, 0, 0).RebuildKelvinPerHour;

        Assert.True(morning > evening);
    }

    [Fact]
    public void RebuildsFuelFromTheMoistureTheAirTookUpOnItsWaySpreadOverTheCloud()
    {
        var flat = MuggyAfternoon.Convection().At(0, 0, 0).RebuildKelvinPerHour;
        var moistening = (MuggyAfternoon with { MoisteningPerBlock = 1e-5 }).Convection().At(0, 0, 0).RebuildKelvinPerHour;

        Assert.Equal(0.2986, moistening - flat, 3);
    }

    [Fact]
    public void RebuildsFuelInColdAirTheSeaWarmsAsItCrossesTowardWarmerWater()
    {
        var evenSea = new ConvectionPlace(ColumnCelsius: 2, Humidity: 0.004, SeaShare: 1, WaterCelsius: 10);
        var warmingSea = evenSea with { WarmingPerBlock = 0.01 };

        Assert.True(warmingSea.Convection().At(0, 0, 0).RebuildKelvinPerHour > evenSea.Convection().At(0, 0, 0).RebuildKelvinPerHour);
    }

    [Fact]
    public void MoistensTheDaysAirOverWetGroundWithTheHeatThatDoesNotWarmIt()
    {
        var wet = MuggyAfternoon with { Humidity = 0.010, EvaporatingKelvin = 5 };

        Assert.Equal(0.0120, wet.Convection().At(0, 0, 0).Humidity, 4);
    }
}
