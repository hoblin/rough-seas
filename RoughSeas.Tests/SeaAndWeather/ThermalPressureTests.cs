using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;
using RoughSeas.Tests.Climate;
using Vintagestory.API.Datastructures;

namespace RoughSeas.Tests.SeaAndWeather;

public class ThermalPressureTests
{
    private const long Seed = 1234;
    private const double Latitude = 0.55;
    private const double MidJanuary = 0.5 / 12;
    private const double MidJuly = 6.5 / 12;
    private const double Middle = 500000;

    private class Ocean(Func<int, int, bool> sea) : IOceanMap
    {
        public int At(int pixelX, int pixelZ) => sea(pixelX * WorldOceanMap.PixelSize, pixelZ * WorldOceanMap.PixelSize) ? 255 : 0;
    }

    private static ThermalPressure Thermal(Func<int, int, bool> sea)
    {
        var ocean = new Ocean(sea);
        var calibration = new OceanCalibration(ClimateFixtures.Config().Ocean);
        var flat = new RegionMaps((_, _) => new IntDataMap2D { Data = new int[40 * 40], Size = 40, TopLeftPadding = 4, BottomRightPadding = 4 },
            () => null, 512 / LandformHeights.PixelSize, 4);
        var map = new StaticMap(ClimateFixtures.Config().Map, ClimateFixtures.Climate(Seed), new SeaShares(ocean, calibration),
            new LandformHeights(flat, () => null, ocean, 110, 256), _ => Latitude, () => calibration.SeaFrom);
        var climate = new ClimateMap(map, new Seasons(ClimateFixtures.Config().Seasons), ClimateFixtures.Climate(Seed), _ => Latitude, () => 108, () => null);
        return new ThermalPressure(Fixtures.Config().Thermal, climate, new Globe(_ => Latitude, Fixtures.BlockMetres));
    }

    [Fact]
    public void RaisesAHighOverAColdContinentInWinter()
    {
        Assert.InRange(Thermal((_, _) => false).Pascals(Middle, Middle, MidJanuary) / 100, 15, 35);
    }

    [Fact]
    public void LowersTheAirOverAWarmContinentInSummer()
    {
        Assert.InRange(Thermal((_, _) => false).Pascals(Middle, Middle, MidJuly) / 100, -35, -10);
    }

    [Fact]
    public void LeavesTheOpenSeaAtItsLatitudesPressure()
    {
        Assert.Equal(0, Thermal((_, _) => true).Pascals(Middle, Middle, MidJanuary));
    }

    [Fact]
    public void RaisesLittleOverAnIslandSmallerThanTheAirsReach()
    {
        var island = Thermal((x, z) => Math.Abs(x - Middle) > 1024 || Math.Abs(z - Middle) > 1024);
        Assert.InRange(island.Pascals(Middle, Middle, MidJanuary) / 100, 0, 1.5);
    }
}
