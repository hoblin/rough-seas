using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using HarmonyLib;
using Vintagestory.ServerMods;

namespace RoughSeas.Climate;

/// <summary>
/// Vanilla holds every pixel of ocean it makes against every point the world forces to be land, the spawn's and its
/// story locations', and our climate asks for the ocean over thousands of regions. This hands the layer only the points
/// inside the piece asked for, which gives the same map.
/// </summary>
[ReliesOn("Vintagestory.ServerMods.MapLayerOceans", "GenLayer", "without its spawn offset, forces land only at a pixel that is itself a point of requireLandAt")]
public static class ForcedLand
{
    private const string HarmonyId = "roughseas.climate.forcedland";

    private static readonly object patchLock = new();
    private static Harmony? harmony;

    public static void Attach()
    {
        lock (patchLock)
        {
            if (harmony != null) return;
            harmony = new Harmony(HarmonyId);
            harmony.Patch(AccessTools.Method("Vintagestory.ServerMods.MapLayerOceans:GenLayer"),
                prefix: new HarmonyMethod(typeof(ForcedLand), nameof(Narrow)), finalizer: new HarmonyMethod(typeof(ForcedLand), nameof(Restore)));
        }
    }

    public static void Detach()
    {
        lock (patchLock)
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
        }
    }

    private static void Narrow(object __instance, int xCoord, int zCoord, int sizeX, int sizeZ, bool ___requiresSpawnOffset, ref List<XZ> ___requireLandAt,
        out List<XZ>? __state)
    {
        __state = null;
        if (___requiresSpawnOffset) return;
        // Held to Restore: a second thread in this layer would otherwise take the narrowed list for the whole one.
        Monitor.Enter(__instance);
        __state = ___requireLandAt;
        ___requireLandAt = ___requireLandAt.Where(at => at.X >= xCoord && at.X < xCoord + sizeX && at.Z >= zCoord && at.Z < zCoord + sizeZ).ToList();
    }

    private static Exception? Restore(object __instance, ref List<XZ> ___requireLandAt, List<XZ>? __state, Exception? __exception)
    {
        if (__state == null) return __exception;
        ___requireLandAt = __state;
        Monitor.Exit(__instance);
        return __exception;
    }
}
