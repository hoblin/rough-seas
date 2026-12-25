using RoughSeas.Climate;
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
        Assert.Equal(39.5, Heights(new FlatOcean(0)).BlocksAboveSea(0, 0, CellBlocks), 3);
    }

    [Fact]
    public void SinksTheGroundUnderTheOceanAsWorldgenDoes()
    {
        Assert.Equal(19.5, Heights(new FlatOcean(60)).BlocksAboveSea(0, 0, CellBlocks), 3);
    }

    [Fact]
    public void LaysTheGroundUnderTheSeaAtTheSeasLevel()
    {
        Assert.Equal(0, Heights(new FlatOcean(255)).BlocksAboveSea(0, 0, CellBlocks), 3);
    }
}
