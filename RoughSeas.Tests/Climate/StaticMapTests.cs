using RoughSeas.Climate;
using Vintagestory.API.Datastructures;

namespace RoughSeas.Tests.Climate;

public class StaticMapTests
{
    private const long Seed = 1234;
    private const int CellBlocks = 512;
    private const int OriginX = 500 * CellBlocks;
    private const double Middle = 0.5 * CellBlocks;

    private class SeaWestOf(int x) : IOceanMap
    {
        public int At(int pixelX, int pixelZ) => pixelX * WorldOceanMap.PixelSize < x ? 255 : 0;
    }

    private class WestQuarterSea : IOceanMap
    {
        public int At(int pixelX, int pixelZ) => pixelX % 16 < 4 ? 255 : 0;
    }

    private static readonly OceanCalibration Calibration = new(ClimateFixtures.Config().Ocean);

    private static StaticMap Map(IOceanMap ocean)
    {
        var flat = new RegionMaps((_, _) => new IntDataMap2D { Data = new int[40 * 40], Size = 40, TopLeftPadding = 4, BottomRightPadding = 4 },
            () => null, CellBlocks / LandformHeights.PixelSize, 4);
        return new StaticMap(ClimateFixtures.Config().Map, ClimateFixtures.Climate(Seed), new SeaShares(ocean, Calibration),
            new LandformHeights(flat, () => null, ocean, 110, 256), _ => 0.5, () => Calibration.SeaFrom);
    }

    [Fact]
    public void CountsTheSeaInACellByTheOceanMap()
    {
        Assert.Equal(0.25, Map(new WestQuarterSea()).Cell(0, 0).SeaShare, 6);
    }

    [Fact]
    public void LaysACoastBetweenTheSeaAndTheLand()
    {
        var map = Map(new SeaWestOf(OriginX));
        Assert.Equal(1, map.SeaShareAt(OriginX - CellBlocks - Middle, Middle), 6);
        Assert.Equal(0.5, map.SeaShareAt(OriginX, Middle), 6);
        Assert.Equal(0, map.SeaShareAt(OriginX + CellBlocks + Middle, Middle), 6);
    }
}
