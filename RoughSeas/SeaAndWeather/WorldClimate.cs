using System;
using Vintagestory.API.Datastructures;
using Vintagestory.ServerMods;
using Climate = Vintagestory.API.Common.Climate;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The world's worldgen climate, loaded or not: a built region's own climate map, and where nothing is built the
/// world's own climate layer, asked as GenMaps asks it for a region. Its temperature is the sea level's, and its
/// rainfall the map's own, before the lift vanilla adds within a few blocks of the sea.
/// </summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's climate map by 2, as this class does")]
[ReliesOn("Vintagestory.Server.ServerWorldMap", "getWorldGenClimateAt", "reads a region's climate map lerped at the position within the region")]
public class WorldClimate(Func<int, int, IntDataMap2D?> built, Func<MapLayerBase?> generator, int regionSize)
{
    private const int Padding = 2;
    // What vanilla's GetClimateAt answers where it knows no climate.
    private const double UnknownCelsius = 4;

    private readonly int pixels = regionSize / TerraGenConfig.climateMapScale;
    private readonly GeneratedMap generated = new(generator, regionSize / TerraGenConfig.climateMapScale, Padding);

    public (double Celsius, double Rainfall) At(double x, double z)
    {
        var regionX = (int)Math.Floor(x / regionSize);
        var regionZ = (int)Math.Floor(z / regionSize);
        if (Map(regionX, regionZ) is not { } map) return (UnknownCelsius, 0);
        var packed = map.GetUnpaddedColorLerpedForNormalizedPos((float)(x / regionSize - regionX), (float)(z / regionSize - regionZ));
        return (Climate.GetScaledAdjustedTemperatureFloat((packed >> 16) & 0xff, 0), ((packed >> 8) & 0xff) / 255.0);
    }

    private IntDataMap2D? Map(int regionX, int regionZ) =>
        built(regionX, regionZ) is { Data.Length: > 0 } map && map.InnerSize == pixels ? map : generated.Tile(regionX, regionZ);
}
