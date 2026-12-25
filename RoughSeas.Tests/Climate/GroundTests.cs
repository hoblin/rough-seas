using RoughSeas.Climate;
using RoughSeas.Tests.SeaAndWeather;
using Vintagestory.API.Datastructures;
using Vintagestory.ServerMods.NoObf;

namespace RoughSeas.Tests.Climate;

public class GroundTests
{
    private const int SeaLevel = 110;
    private const int MapSizeY = 256;
    private const int CellBlocks = 512;
    private const int Padding = 4;
    private const int LandformPixels = CellBlocks / 16;

    private class FlatOcean(int value) : IOceanMap
    {
        public int At(int pixelX, int pixelZ) => value;
    }

    private class WestQuarterSea : IOceanMap
    {
        public int At(int pixelX, int pixelZ) => pixelX % 16 < 4 ? 255 : 0;
    }

    private static LandformVariant SurfaceAt(int y) => new()
    {
        TerrainYThresholds = Enumerable.Range(0, MapSizeY).Select(level => level < y ? 0f : 1f).ToArray()
    };

    private static RegionMaps OneLandform() => new((_, _) => new IntDataMap2D
    {
        Data = new int[(LandformPixels + 2 * Padding) * (LandformPixels + 2 * Padding)],
        Size = LandformPixels + 2 * Padding,
        TopLeftPadding = Padding,
        BottomRightPadding = Padding
    }, () => throw new InvalidOperationException("the region is built"), LandformPixels, Padding);

    private static LandformHeights Heights(IOceanMap ocean) => new(OneLandform(), () => [SurfaceAt(150)], ocean, SeaLevel, MapSizeY);

    [Fact]
    public void EstimatesTheGroundFromTheLandformsCurve()
    {
        Assert.Equal(39.5, Heights(new FlatOcean(0)).MetresAboveSea(0, 0, CellBlocks), 3);
    }

    [Fact]
    public void SinksTheGroundUnderTheOceanAsWorldgenDoes()
    {
        Assert.Equal(0, Heights(new FlatOcean(255)).MetresAboveSea(0, 0, CellBlocks), 3);
    }

    [Fact]
    public void CountsTheSeaInACellByTheCalibratedOceanMap()
    {
        Assert.Equal(0.25, new SeaShares(new WestQuarterSea(), new OceanCalibration(Fixtures.ClimateConfig().Ocean)).Of(0, 0, CellBlocks), 6);
    }
}
