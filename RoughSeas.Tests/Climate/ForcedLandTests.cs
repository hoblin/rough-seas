using RoughSeas.Climate;
using Vintagestory.ServerMods;

namespace RoughSeas.Tests.Climate;

public class ForcedLandTests
{
    private const int Side = 26;

    private static readonly List<XZ> Spawn = Square(500, 500, 8);
    private static readonly List<XZ> StoryLocations = [.. Spawn, .. Square(620, 480, 40), .. Square(300, 700, 40)];

    private static List<XZ> Square(int x, int z, int side) =>
        Enumerable.Range(0, side * side).Select(i => new XZ(x + i % side, z + i / side)).ToList();

    private static int[][] Pieces()
    {
        var layer = GenMaps.GetOceanMapGen(1875, 0, TerraGenConfig.oceanMapScale, 5, StoryLocations, false);
        return new[] { (490, 490), (610, 470), (650, 510), (900, 900) }.Select(at => layer.GenLayer(at.Item1, at.Item2, Side, Side)).ToArray();
    }

    [Fact]
    public void KeepsTheOceanMapVanillaMakes()
    {
        var vanilla = Pieces();
        ForcedLand.Attach();
        try
        {
            Assert.Equal(vanilla, Pieces());
        }
        finally
        {
            ForcedLand.Detach();
        }
        Assert.Contains(vanilla[0], ocean => ocean < 255);
        Assert.All(vanilla[3], ocean => Assert.Equal(255, ocean));
    }
}
