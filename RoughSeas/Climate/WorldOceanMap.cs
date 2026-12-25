using Vintagestory.ServerMods;

namespace RoughSeas.Climate;

public interface IOceanMap
{
    int At(int pixelX, int pixelZ);
}

/// <summary>The world's ocean map by pixel, from its <see cref="RegionMaps"/>.</summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's ocean map by 5, as Padding does")]
public class WorldOceanMap(RegionMaps maps) : IOceanMap
{
    public static readonly int PixelSize = TerraGenConfig.oceanMapScale;
    // GenMaps pads a region's ocean map by as much; the blur at a region's edge then matches the built regions' maps.
    public const int Padding = 5;

    public int At(int pixelX, int pixelZ) => maps.At(pixelX, pixelZ) ?? 0;
}
