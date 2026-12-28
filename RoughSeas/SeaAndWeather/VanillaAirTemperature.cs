using System;
using System.Collections.Concurrent;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// Adds the warmth the wind brought to vanilla's temperature, on both sides. What the weather itself reads of the climate
/// goes through <see cref="ClimateAlone{T}"/>, which leaves that warmth out.
/// </summary>
public static class VanillaAirTemperature
{
    private const string HarmonyId = "roughseas.seaandweather.airtemperature";

    private static readonly AccessTools.FieldRef<ModTemperature, ICoreAPI> Api = AccessTools.FieldRefAccess<ModTemperature, ICoreAPI>("api");
    private static readonly ConcurrentDictionary<EnumAppSide, SeaWeatherSystem> systems = [];
    private static readonly object patchLock = new();
    private static Harmony? harmony;

    [ThreadStatic] private static bool climateOnly;

    public static void Attach(SeaWeatherSystem system, EnumAppSide side)
    {
        systems[side] = system;
        lock (patchLock)
        {
            if (harmony != null) return;
            harmony = new Harmony(HarmonyId);
            harmony.Patch(AccessTools.Method(typeof(ModTemperature), "updateTemperature"),
                postfix: new HarmonyMethod(typeof(VanillaAirTemperature), nameof(Brought)) { priority = Priority.Low });
        }
    }

    public static void Detach(EnumAppSide side)
    {
        systems.TryRemove(side, out _);
        lock (patchLock)
        {
            if (!systems.IsEmpty) return;
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
        }
    }

    public static T ClimateAlone<T>(Func<T> read)
    {
        var outer = climateOnly;
        climateOnly = true;
        try
        {
            return read();
        }
        finally
        {
            climateOnly = outer;
        }
    }

    [ReliesOn("Vintagestory.GameContent.ModTemperature", "updateTemperature", "sets the temperature from the worldgen one, the season, the day and the noise for the date it is given")]
    private static void Brought(ModTemperature __instance, ref ClimateCondition climate, BlockPos pos, double totalDays)
    {
        if (climateOnly) return;
        var api = Api(__instance);
        if (!systems.TryGetValue(api.Side, out var system) || system.AirWarmthAt(pos.X + 0.5, pos.Z + 0.5, totalDays) is not { } warmth) return;
        climate.Temperature += (float)warmth;
    }
}
