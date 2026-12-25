using System;
using System.Collections.Generic;
using System.Threading;
using HarmonyLib;
using Vintagestory.ServerMods;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// Vanilla's chunk thread asks the world's ocean and climate layers unlocked, and their noise keeps shared state, the
/// climate's shared with the landform layer too; this makes every call on those instances take the lock
/// <see cref="GeneratedOcean"/> and <see cref="WorldClimate"/> take, so asking them from our threads can't corrupt the
/// world's generation. The patch sits on each layer's type and locks only the world's instances; it is the outermost
/// patch, so the lock holds around whatever else runs.
/// </summary>
[ReliesOn("Vintagestory.ServerMods.GenMaps", "OnMapRegionGen", "vanilla's chunk thread asks the ocean, climate and landform layers unlocked")]
[ReliesOn("Vintagestory.ServerMods.GenMaps", "initWorldGen", "hands one NoiseClimate to the climate layer and the landform layer")]
public static class GenLayerLock
{
    private const string HarmonyId = "roughseas.seaandweather.genlayers";

    private static readonly object patchLock = new();
    private static readonly HashSet<Type> patched = [];
    private static readonly Dictionary<MapLayerBase, MapLayerBase> guards = new(ReferenceEqualityComparer.Instance);
    private static Harmony? harmony;

    /// <summary>Makes every call on <paramref name="layer"/> hold <paramref name="guard"/>'s lock, the one our own reads of <paramref name="guard"/> take.</summary>
    [ReachedAtRuntime]
    public static void Attach(MapLayerBase layer, MapLayerBase guard)
    {
        lock (patchLock)
        {
            guards[layer] = guard;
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
            guards.Clear();
        }
    }

    private static void Enter(MapLayerBase __instance, out MapLayerBase? __state)
    {
        lock (patchLock) __state = guards.GetValueOrDefault(__instance);
        if (__state != null) Monitor.Enter(__state);
    }

    private static Exception? Exit(MapLayerBase? __state, Exception? __exception)
    {
        if (__state != null) Monitor.Exit(__state);
        return __exception;
    }
}
