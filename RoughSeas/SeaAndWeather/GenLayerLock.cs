using System;
using System.Collections.Generic;
using System.Threading;
using HarmonyLib;
using Vintagestory.ServerMods;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// Vanilla's chunk thread asks the world's ocean and climate layers unlocked, and their noise keeps shared state; this
/// makes every call on those instances take the lock <see cref="GeneratedOcean"/> and <see cref="WorldClimate"/> take,
/// so asking them from our threads can't corrupt the world's generation. The patch sits on each layer's type and locks
/// only the world's instances; it is the outermost patch, so the lock holds around whatever else runs.
/// </summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "vanilla's chunk thread asks the ocean and climate layers unlocked")]
public static class GenLayerLock
{
    private const string HarmonyId = "roughseas.seaandweather.genlayers";

    private static readonly object patchLock = new();
    private static readonly HashSet<Type> patched = [];
    private static readonly HashSet<MapLayerBase> locked = new(ReferenceEqualityComparer.Instance);
    private static Harmony? harmony;

    [ReachedAtRuntime]
    public static void Attach(MapLayerBase layer)
    {
        lock (patchLock)
        {
            locked.Add(layer);
            harmony ??= new Harmony(HarmonyId);
            if (!patched.Add(layer.GetType())) return;
            harmony.Patch(AccessTools.Method(layer.GetType(), nameof(MapLayerBase.GenLayer)),
                prefix: new HarmonyMethod(typeof(GenLayerLock), nameof(Enter)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(GenLayerLock), nameof(Exit)) { priority = Priority.Last });
        }
    }

    public static void Detach()
    {
        lock (patchLock)
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
            patched.Clear();
            locked.Clear();
        }
    }

    private static void Enter(MapLayerBase __instance, out bool __state)
    {
        lock (patchLock) __state = locked.Contains(__instance);
        if (__state) Monitor.Enter(__instance);
    }

    private static Exception? Exit(MapLayerBase __instance, bool __state, Exception? __exception)
    {
        if (__state) Monitor.Exit(__instance);
        return __exception;
    }
}
