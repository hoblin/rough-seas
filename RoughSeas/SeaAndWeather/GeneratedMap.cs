using System;
using System.Collections.Concurrent;
using Vintagestory.API.Datastructures;
using Vintagestory.ServerMods;

namespace RoughSeas.SeaAndWeather;

/// <summary>A world map layer's values where nothing is built yet, asked of the world's own layer in padded tiles, as GenMaps asks it for a region.</summary>
public class GeneratedMap(Func<MapLayerBase?> generator, int tilePixels, int padding)
{
    private const int CacheLimit = 2048;

    private readonly ConcurrentDictionary<(int X, int Z), IntDataMap2D> tiles = new(Environment.ProcessorCount, 0);
    private MapLayerBase? layer;

    public IntDataMap2D? Tile(int tileX, int tileZ)
    {
        if ((layer ??= generator()) == null) return null;
        if (tiles.TryGetValue((tileX, tileZ), out var tile)) return tile;
        if (tiles.Count > CacheLimit) tiles.Clear();
        return tiles.GetOrAdd((tileX, tileZ), static (key, map) => map.Generate(key.X, key.Z), this);
    }

    private IntDataMap2D Generate(int tileX, int tileZ)
    {
        var size = tilePixels + 2 * padding;
        int[] data;
        lock (layer!)
        {
            data = layer.GenLayer(tileX * tilePixels - padding, tileZ * tilePixels - padding, size, size);
        }
        return new IntDataMap2D { Data = data, Size = size, TopLeftPadding = padding, BottomRightPadding = padding };
    }
}
