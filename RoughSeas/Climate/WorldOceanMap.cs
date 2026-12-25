using System;
using Vintagestory.ServerMods;

namespace RoughSeas.Climate;

public interface IOceanMap
{
    int At(int pixelX, int pixelZ);

    int Sample(int pixelX, int pixelZ) => At(pixelX, pixelZ);
}

/// <summary>The world's ocean map by pixel, from its <see cref="RegionMaps"/>.</summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's ocean map by 5, as Padding does")]
public class WorldOceanMap(RegionMaps maps) : IOceanMap
{
    public static readonly int PixelSize = TerraGenConfig.oceanMapScale;
    // GenMaps pads a region's ocean map by as much; the blur at a region's edge then matches the built regions' maps.
    public const int Padding = 5;

    public int At(int pixelX, int pixelZ)
    {
        var perRegion = maps.PixelsPerRegion;
        var regionX = (int)Math.Floor((double)pixelX / perRegion);
        var regionZ = (int)Math.Floor((double)pixelZ / perRegion);
        return maps.Of(regionX, regionZ)?.GetUnpaddedInt(pixelX - regionX * perRegion, pixelZ - regionZ * perRegion) ?? 0;
    }

    public int Sample(int pixelX, int pixelZ) => maps.Pixel(pixelX, pixelZ) ?? 0;
}
