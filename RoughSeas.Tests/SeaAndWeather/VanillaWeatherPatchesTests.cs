using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class VanillaWeatherPatchesTests
{
    private const double RainCloudBrightness = 0.55;

    private static readonly VanillaConfig Vanilla = Fixtures.Config().Vanilla;

    [Fact]
    public void LeavesAShowersCloudAsVanillaDrawsIt()
    {
        Assert.Equal(RainCloudBrightness, VanillaWeatherPatches.CloudBrightness(RainCloudBrightness, stormPresence: 0, Vanilla));
    }

    [Fact]
    public void DarkensAStormsCloudsBeyondVanillasRainCloud()
    {
        Assert.True(VanillaWeatherPatches.CloudBrightness(RainCloudBrightness, stormPresence: 1, Vanilla) < RainCloudBrightness - 0.2);
    }

    [Fact]
    public void DarkensTheCloudsMoreWhereTheStormBlowsHarder()
    {
        Assert.True(VanillaWeatherPatches.CloudBrightness(RainCloudBrightness, 0.9, Vanilla) < VanillaWeatherPatches.CloudBrightness(RainCloudBrightness, 0.3, Vanilla));
    }
}
