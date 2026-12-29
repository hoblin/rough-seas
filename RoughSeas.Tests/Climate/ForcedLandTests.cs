using RoughSeas.Climate;
using Vintagestory.ServerMods;

namespace RoughSeas.Tests.Climate;

public class ForcedLandTests
{
    private const int RegionPixels = 26;
    private const int NoLandAnywhere = 255;

    private static readonly List<XZ> Spawn = Square(x: 500, z: 500, side: 8);
    private static readonly List<XZ> StoryLocations = [.. Spawn, .. Square(x: 620, z: 480, side: 40), .. Square(x: 300, z: 700, side: 40)];

    private static readonly (int X, int Z) AtSpawn = (490, 490), AtAStoryLocation = (610, 470), AtItsCorner = (650, 510), FarFromAny = (900, 900);

    private static List<XZ> Square(int x, int z, int side) =>
        Enumerable.Range(0, side * side).Select(i => new XZ(x + i % side, z + i / side)).ToList();

    /// <summary>The ocean layer of a world all of sea but for the land its story forces, as one world has one.</summary>
    private static MapLayerBase Oceans() =>
        GenMaps.GetOceanMapGen(seed: 1875, landcover: 0, TerraGenConfig.oceanMapScale, oceanScaleMul: 5, StoryLocations, requiresSpawnOffset: false);

    [Fact]
    public void KeepsTheOceanMapVanillaMakesRegionAfterRegion()
    {
        (int X, int Z)[] places = [AtSpawn, FarFromAny, AtAStoryLocation, AtItsCorner, AtSpawn];
        int[][] MapsOf(MapLayerBase oceans) => [.. places.Select(at => oceans.GenLayer(at.X, at.Z, RegionPixels, RegionPixels))];
        var vanilla = MapsOf(Oceans());
        Assert.Contains(vanilla[0], ocean => ocean < NoLandAnywhere);
        ForcedLand.Attach();
        try
        {
            Assert.Equal(vanilla, MapsOf(Oceans()));
        }
        finally
        {
            ForcedLand.Detach();
        }
    }
}
