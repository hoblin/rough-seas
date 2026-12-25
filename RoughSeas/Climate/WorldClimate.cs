using System;
using VanillaClimate = Vintagestory.API.Common.Climate;

namespace RoughSeas.Climate;

/// <summary>
/// The world's worldgen climate at a position, from its <see cref="RegionMaps"/>. Its temperature is the sea level's,
/// and its rainfall the map's own, before the lift vanilla adds by the height above the sea.
/// </summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "pads a region's climate map by 2, as Padding does")]
[ReliesOn("Vintagestory.Server.ServerWorldMap", "getWorldGenClimateAt", "reads a region's climate map lerped at the position within the region")]
public class WorldClimate(RegionMaps maps, int regionSize)
{
    public const int Padding = 2;
    // What vanilla's GetClimateAt answers where it knows no climate.
    private const double UnknownCelsius = 4;

    public (double Celsius, double Rainfall) At(double x, double z)
    {
        var regionX = (int)Math.Floor(x / regionSize);
        var regionZ = (int)Math.Floor(z / regionSize);
        if (maps.Of(regionX, regionZ) is not { } map) return (UnknownCelsius, 0);
        var packed = map.GetUnpaddedColorLerpedForNormalizedPos((float)(x / regionSize - regionX), (float)(z / regionSize - regionZ));
        return (VanillaClimate.GetScaledAdjustedTemperatureFloat((packed >> 16) & 0xff, 0), ((packed >> 8) & 0xff) / 255.0);
    }
}
