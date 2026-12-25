using System;
using System.Linq;
using Vintagestory.ServerMods;
using Vintagestory.ServerMods.NoObf;

namespace RoughSeas.Climate;

[ReliesOn("Vintagestory.ServerMods.GenTerra", "generate",
    "lays solid rock where the column's noise exceeds its landforms' Y threshold, read that far above the block as the ocean map's value times MapSizeY/256 · ⅓")]
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's landform map by TerraGenConfig.landformMapPadding")]
public class LandformHeights(RegionMaps landforms, Func<LandformVariant[]?> variants, IOceanMap ocean, int seaLevel, int mapSizeY)
{
    private const double MedianThreshold = 0.5;
    private const double OceanSubmersionPerValue = 1 / 3.0;

    private double[]? surfaces;

    public static int PixelSize => TerraGenConfig.landformMapScale;

    public double MetresAboveSea(int x, int z, int blocks)
    {
        if ((surfaces ??= Surfaces()) is not { Length: > 0 } heights) return 0;
        var pixels = blocks / PixelSize;
        var perRegion = landforms.PixelsPerRegion;
        var submersion = mapSizeY / 256 * OceanSubmersionPerValue;
        var total = 0.0;
        for (var dz = 0; dz < pixels; dz++)
        for (var dx = 0; dx < pixels; dx++)
        {
            var (pixelX, pixelZ) = (x / PixelSize + dx, z / PixelSize + dz);
            var (regionX, regionZ) = (Math.DivRem(pixelX, perRegion, out var inX), Math.DivRem(pixelZ, perRegion, out var inZ));
            if (landforms.Of(regionX, regionZ)?.GetUnpaddedInt(inX, inZ) is not { } index || index < 0 || index >= heights.Length) continue;
            var oceanValue = ocean.At(pixelX * PixelSize / WorldOceanMap.PixelSize, pixelZ * PixelSize / WorldOceanMap.PixelSize);
            total += Math.Max(0, heights[index] - oceanValue * submersion - seaLevel);
        }
        return total / (pixels * pixels);
    }

    private double[]? Surfaces() => variants()?.Select(Surface).ToArray();

    private static double Surface(LandformVariant variant)
    {
        var thresholds = variant.TerrainYThresholds;
        for (var y = 1; y < thresholds.Length; y++)
        {
            if (thresholds[y] < MedianThreshold) continue;
            var below = thresholds[y - 1];
            return y - 1 + (MedianThreshold - below) / Math.Max(1e-9, thresholds[y] - below);
        }
        return thresholds.Length;
    }
}
