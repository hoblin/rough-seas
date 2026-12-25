using System;
using System.Collections.Concurrent;
using Vintagestory.API.Datastructures;
using Vintagestory.ServerMods;

namespace RoughSeas.Climate;

/// <summary>
/// One of the world's region maps, loaded or not: a loaded region's own, and elsewhere the world's own layer, asked
/// in a padded region as GenMaps asks it, under the lock <see cref="GenLayerLock"/> makes vanilla take too.
/// </summary>
public class RegionMaps(Func<int, int, IntDataMap2D?> loaded, Func<MapLayerBase?> generator, int pixelsPerRegion, int padding)
{
    private const int CacheLimit = 2048;

    private readonly ConcurrentDictionary<(int X, int Z), IntDataMap2D> generated = new(Environment.ProcessorCount, 0);
    private MapLayerBase? layer;

    public int PixelsPerRegion => pixelsPerRegion;

    public IntDataMap2D? Of(int regionX, int regionZ)
    {
        if (loaded(regionX, regionZ) is { Data.Length: > 0 } own && own.InnerSize == pixelsPerRegion) return own;
        if ((layer ??= generator()) == null) return null;
        if (generated.TryGetValue((regionX, regionZ), out var map)) return map;
        if (generated.Count > CacheLimit) generated.Clear();
        return generated.GetOrAdd((regionX, regionZ), static (key, maps) => maps.Generate(key.X, key.Z), this);
    }

    /// <summary>One pixel as its region's map holds it, asked of the layer in a window padded as a region is when not built or cached.</summary>
    public int? Pixel(int pixelX, int pixelZ)
    {
        var (regionX, regionZ) = ((int)Math.Floor((double)pixelX / pixelsPerRegion), (int)Math.Floor((double)pixelZ / pixelsPerRegion));
        var (inX, inZ) = (pixelX - regionX * pixelsPerRegion, pixelZ - regionZ * pixelsPerRegion);
        if (loaded(regionX, regionZ) is { Data.Length: > 0 } own && own.InnerSize == pixelsPerRegion) return own.GetUnpaddedInt(inX, inZ);
        if (generated.TryGetValue((regionX, regionZ), out var map)) return map.GetUnpaddedInt(inX, inZ);
        if ((layer ??= generator()) == null) return null;
        var size = 2 * padding + 1;
        lock (layer)
        {
            return layer.GenLayer(pixelX - padding, pixelZ - padding, size, size)[padding * size + padding];
        }
    }

    private IntDataMap2D Generate(int regionX, int regionZ)
    {
        var size = pixelsPerRegion + 2 * padding;
        int[] data;
        lock (layer!)
        {
            data = layer.GenLayer(regionX * pixelsPerRegion - padding, regionZ * pixelsPerRegion - padding, size, size);
        }
        return new IntDataMap2D { Data = data, Size = size, TopLeftPadding = padding, BottomRightPadding = padding };
    }
}
