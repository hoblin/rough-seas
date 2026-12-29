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

    /// <summary>A world all of sea but for the land its story forces.</summary>
    private static int[] OceanMap((int X, int Z) at) =>
        GenMaps.GetOceanMapGen(seed: 1875, landcover: 0, TerraGenConfig.oceanMapScale, oceanScaleMul: 5, StoryLocations, requiresSpawnOffset: false)
            .GenLayer(at.X, at.Z, RegionPixels, RegionPixels);

    [Fact]
    public void KeepsTheOceanMapVanillaMakes()
    {
        (int X, int Z)[] places = [AtSpawn, AtAStoryLocation, AtItsCorner, FarFromAny];
        var vanilla = places.Select(OceanMap).ToArray();
        Assert.Contains(vanilla[0], ocean => ocean < NoLandAnywhere);
        ForcedLand.Attach();
        try
        {
            Assert.Equal(vanilla, places.Select(OceanMap).ToArray());
        }
        finally
        {
            ForcedLand.Detach();
        }
    }
}
