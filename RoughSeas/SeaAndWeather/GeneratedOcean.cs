using System;
using Vintagestory.ServerMods;

namespace RoughSeas.SeaAndWeather;

/// <summary>The world's ocean map where nothing is built yet, from the world's own layer, the way GenMaps builds a region's.</summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's ocean map by 5, as this class does")]
public class GeneratedOcean(Func<MapLayerBase?> generator) : IOceanMap
{
    private const int TilePixels = 16;
    // GenMaps pads a region's ocean map by as much; the blur at a tile's edge then matches the built regions' maps.
    private const int Padding = 5;

    private readonly GeneratedMap map = new(generator, TilePixels, Padding);

    public int At(int pixelX, int pixelZ)
    {
        var tileX = (int)Math.Floor((double)pixelX / TilePixels);
        var tileZ = (int)Math.Floor((double)pixelZ / TilePixels);
        return map.Tile(tileX, tileZ)?.GetUnpaddedInt(pixelX - tileX * TilePixels, pixelZ - tileZ * TilePixels) ?? 0;
    }
}
