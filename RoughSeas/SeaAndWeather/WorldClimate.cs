using System;
using System.Collections.Concurrent;
using Vintagestory.API.Datastructures;
using Climate = Vintagestory.API.Common.Climate;
using Vintagestory.ServerMods;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The world's worldgen climate at sea level, loaded or not: a built region's own climate map, and where nothing is
/// built the world's own climate layer, asked as GenMaps asks it for a region.
/// </summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's climate map by 2, as this class does")]
[ReliesOn("Vintagestory.Server.ServerWorldMap", "getWorldGenClimateAt", "reads a region's climate map lerped at the position within the region")]
public class WorldClimate(Func<int, int, IntDataMap2D?> built, Func<MapLayerBase?> generator, int regionSize)
{
    private const int Padding = 2;
    private const int CacheLimit = 1024;
    // What vanilla's GetClimateAt answers where it knows no climate.
    private const double UnknownCelsius = 4;

    private readonly ConcurrentDictionary<(int X, int Z), IntDataMap2D> generated = new(Environment.ProcessorCount, 0);
    private MapLayerBase? layer;

    public (double Celsius, double Rainfall) At(double x, double z)
    {
        var regionX = (int)Math.Floor(x / regionSize);
        var regionZ = (int)Math.Floor(z / regionSize);
        if (Map(regionX, regionZ) is not { } map) return (UnknownCelsius, 0);
        var packed = map.GetUnpaddedColorLerpedForNormalizedPos((float)(x / regionSize - regionX), (float)(z / regionSize - regionZ));
        return (
            Climate.GetScaledAdjustedTemperatureFloat((packed >> 16) & 0xff, 0),
            Climate.GetRainFall((packed >> 8) & 0xff, Climate.Sealevel) / 255.0
        );
    }

    private IntDataMap2D? Map(int regionX, int regionZ)
    {
        if (built(regionX, regionZ) is { Data.Length: > 0 } map) return map;
        if ((layer ??= generator()) == null) return null;
        if (generated.TryGetValue((regionX, regionZ), out map!)) return map;
        if (generated.Count > CacheLimit) generated.Clear();
        return generated.GetOrAdd((regionX, regionZ), static (region, climate) => climate.Generate(region.X, region.Z), this);
    }

    private IntDataMap2D Generate(int regionX, int regionZ)
    {
        var pixels = regionSize / TerraGenConfig.climateMapScale;
        var size = pixels + 2 * Padding;
        int[] data;
        lock (layer!)
        {
            data = layer.GenLayer(regionX * pixels - Padding, regionZ * pixels - Padding, size, size);
        }
        return new IntDataMap2D { Data = data, Size = size, TopLeftPadding = Padding, BottomRightPadding = Padding };
    }
}
