using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class VortexTests
{
    private const double Air = 1.225;
    private const double Midlatitude = 1e-4;

    private static readonly VortexShape Hurricane = new(0, 1, 5000, 40000, 1.5, Low: true);
    private static readonly VortexShape Depression = new(2000, 300000, 0, 1, 1.5, Low: true);

    [Fact]
    public void BlowsHardestAtTheEyewallOfAWarmCore()
    {
        Assert.Equal(47.5, Hurricane.GradientWind(40000, 0, Air), 0);
    }

    [Fact]
    public void LeavesTheEyeCalm()
    {
        Assert.InRange(Hurricane.GradientWind(2000, 0, Air), 0, 1);
    }

    [Fact]
    public void ReachesGaleFourTimesFurtherOutThanTheEyewall()
    {
        Assert.InRange(Hurricane.GradientWind(160000, 5e-5, Air), 17, 25);
    }

    [Fact]
    public void BlowsRoundABroadLowSlowerThanItsGeostrophicWind()
    {
        Assert.Equal(13.7, Depression.GradientWind(300000, Midlatitude, Air), 1);
    }

    [Fact]
    public void DeepensItsCentreByItsDepth()
    {
        Assert.Equal(-2000, Depression.Pascals(0), 6);
    }

    [Fact]
    public void HoldsAHighsWindToHalfTheTurningAtItsRadius()
    {
        var high = new VortexShape(5000, 300000, 0, 1, 1.5, Low: false);
        Assert.Equal(15, high.GradientWind(300000, Midlatitude, Air), 6);
    }
}
