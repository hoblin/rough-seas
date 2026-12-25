using System.Collections.Concurrent;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RoughSeas.Climate;

/// <summary>
/// Puts our seasons in vanilla's temperature by adding the difference from vanilla's own, so whatever else adds to it
/// still does. A client that holds no sea's air for a place keeps vanilla's swing there.
/// </summary>
public static class VanillaTemperature
{
    private const string HarmonyId = "roughseas.climate.temperature";

    private static readonly AccessTools.FieldRef<ModTemperature, ICoreAPI> Api = AccessTools.FieldRefAccess<ModTemperature, ICoreAPI>("api");
    private static readonly ConcurrentDictionary<EnumAppSide, ClimateModSystem> systems = [];
    private static readonly object patchLock = new();
    private static Harmony? harmony;

    public static void Attach(ClimateModSystem system, EnumAppSide side)
    {
        systems[side] = system;
        lock (patchLock)
        {
            if (harmony != null) return;
            harmony = new Harmony(HarmonyId);
            harmony.Patch(AccessTools.Method(typeof(ModTemperature), "updateTemperature"), postfix: new HarmonyMethod(typeof(VanillaTemperature), nameof(Season)));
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

    [ReliesOn("Vintagestory.GameContent.ModTemperature", "updateTemperature", "adds the season Seasons.Land gives, with the day's swing and noise, to the worldgen temperature")]
    private static void Season(ModTemperature __instance, ref ClimateCondition climate, BlockPos pos, double yearRel)
    {
        var api = Api(__instance);
        if (!systems.TryGetValue(api.Side, out var system) || system.MaritimeAt(pos.X, pos.Z) is not { } maritime) return;
        var calendar = api.World.Calendar;
        var latitude = calendar.OnGetLatitude(pos.Z);
        var seasons = system.Seasons;
        var seasonOverride = calendar.SeasonOverride;
        climate.Temperature += (float)(maritime * (seasons.Sea(latitude, yearRel, seasonOverride) - seasons.Land(latitude, yearRel, seasonOverride)));
    }
}
