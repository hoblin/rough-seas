using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using RoughSeas.Logging;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// Vanilla draws our sky: each cloud tile its renderer lays out takes our look, the light and the fog at the player are
/// ours, and the tiles stand still on the world, so the clouds stand where the map has them rather than drifting by each
/// client's own clock. Where the map holds nothing yet, and while <c>/weather setprecip</c> overrides the weather, vanilla's
/// own clouds stand there, still.
/// </summary>
public static class VanillaSky
{
    private const string HarmonyId = "roughseas.seaandweather.sky";
    private const int MostTiles = 65536;

    /// <summary>How long vanilla's cloud thread sleeps between its passes over the tiles, s: the <c>Thread.Sleep(40)</c> in the constructors of CloudRenderer and CloudRendererMap.</summary>
    [ReliesOn("Vintagestory.GameContent.CloudRenderer", ".ctor", "starts the cloud thread, which sleeps 40 ms between its passes over the tiles")]
    [ReliesOn("FluffyClouds.CloudRendererMap", ".ctor", "starts the cloud thread, which sleeps 40 ms between its passes over the tiles")]
    private const double PassSeconds = 0.04;

    private static readonly ConditionalWeakTable<WeatherDataReaderBase, StrongBox<TileLook?>> current = [];
    private static readonly ConcurrentDictionary<(int X, int Z), TileLook> tiles = new();
    private static Harmony? harmony;
    private static SeaWeatherSystem? sea;
    private static ICoreClientAPI? capi;
    private static SkyLook? sky;
    private static (long Second, double PerMetre, double Light) atPlayer = (-1, 0, 1);
    private static (double Light, double PerMetre) logged = (-1, -1);

    /// <summary>A change of light or fog at the player this large, as a share, is logged.</summary>
    private const double LoggedChange = 0.1;

    /// <summary>Fog thinner than this, 4 km to see, counts as this much when judging whether it changed enough to log.</summary>
    private const double LeastLoggedPerMetre = 1e-3;

    public static void Attach(SeaWeatherSystem system, ICoreClientAPI api)
    {
        (sea, capi) = (system, api);
        if (harmony != null) return;
        harmony = new Harmony(HarmonyId);
        var reader = typeof(WeatherDataReaderBase);
        Patch(AccessTools.Method(reader, nameof(WeatherDataReaderBase.LoadLerp), [typeof(Vec3d), typeof(bool), typeof(float), typeof(float), typeof(float)]), nameof(LookHere), Priority.Low);
        Patch(AccessTools.Method(reader, "pgetBlendedCloudThicknessAt"), nameof(Thickness));
        Patch(AccessTools.Method(reader, "pgetBlendedCloudOpaqueness"), nameof(Opacity));
        Patch(AccessTools.Method(reader, "pgetBlendedCloudBrightness"), nameof(Brightness));
        Patch(AccessTools.Method(reader, "pgetBlendedThinCloudModeness"), nameof(Flat));
        Patch(AccessTools.Method(reader, "pgetBlendedUndulatingCloudModeness"), nameof(Still));
        Patch(AccessTools.Method(reader, "updateAdjacentAndBlendWeatherData"), nameof(Ambient));
        Patch(AccessTools.Method(typeof(CloudRenderer), nameof(CloudRenderer.CloudTick)), nameof(HeldInPlace));
        Patch(AccessTools.Method(typeof(FluffyClouds.CloudRendererMap), nameof(FluffyClouds.CloudRendererMap.CloudTick)), nameof(MapHeldInPlace));
        api.Event.LeaveWorld += Detach;
    }

    public static void Detach()
    {
        harmony?.UnpatchAll(HarmonyId);
        (harmony, sea, capi, sky) = (null, null, null, null);
        tiles.Clear();
    }

    private static void Patch(MethodBase target, string patch, int priority = Priority.High) =>
        harmony!.Patch(target, postfix: new HarmonyMethod(typeof(VanillaSky), patch) { priority = priority });

    private static SkyLook? Sky()
    {
        if (sea == null || capi == null) return null;
        return sky ??= new SkyLook(sea.Config.Sky, sea.Map, capi.World.Seed, sea.Config.Convection.Column.TropopauseMetres);
    }

    [ReliesOn("FluffyClouds.CloudRendererMap", "UpdateCloudTilesOffThread", "calls LoadLerp at each tile's corner, then the reader's blended getters for that tile, and recomputes rain one pass in 11")]
    [ReliesOn("Vintagestory.GameContent.CloudRenderer", "UpdateCloudTilesOffThread", "calls LoadLerp at each tile's corner, then the reader's blended getters for that tile, and recomputes rain one pass in 11")]
    private static void LookHere(Vec3d pos, bool useArgValues, WeatherDataReaderBase __instance, WeatherSystemBase ___ws)
    {
        if (__instance is not WeatherDataReaderPreLoad || ___ws is WeatherSystemClient { WeatherDataAtPlayer: var player } && player == __instance) return;
        var look = current.GetOrCreateValue(__instance);
        var (x, z) = (pos.X + SkyLook.TileBlocks / 2.0, pos.Z + SkyLook.TileBlocks / 2.0);
        if (Sky() is not { } sky || ___ws.OverridePrecipitation != null || !sky.Covers(x, z))
        {
            look.Value = null;
            return;
        }
        var key = ((int)Math.Floor(pos.X / SkyLook.TileBlocks), (int)Math.Floor(pos.Z / SkyLook.TileBlocks));
        if (useArgValues && tiles.TryGetValue(key, out var held))
        {
            look.Value = held;
            return;
        }
        if (tiles.Count > MostTiles) tiles.Clear();
        look.Value = tiles[key] = sky.TileAt(x, z);
    }

    private static TileLook? Look(WeatherDataReaderBase reader) => current.TryGetValue(reader, out var look) ? look.Value : null;

    [ReliesOn("Vintagestory.GameContent.WeatherDataReaderBase", "pgetBlendedCloudThicknessAt", "holds the tile's thickness itself; its public wrappers are inlined past any patch")]
    private static void Thickness(ref double __result, WeatherDataReaderBase __instance)
    {
        if (Look(__instance) is { } look) __result = look.Thickness;
    }

    private static void Opacity(ref double __result, WeatherDataReaderBase __instance)
    {
        if (Look(__instance) is { } look) __result = look.Opacity;
    }

    [ReliesOn("Vintagestory.GameContent.WeatherDataReaderBase", "pgetBlendedCloudBrightness", "scales the brightness by b, the light the caller passes")]
    private static void Brightness(float b, ref double __result, WeatherDataReaderBase __instance)
    {
        if (Look(__instance) is { } look) __result = b * look.Brightness;
    }

    private static void Flat(ref double __result, WeatherDataReaderBase __instance)
    {
        if (Look(__instance) is { } look) __result = look.Flat;
    }

    private static void Still(ref double __result, WeatherDataReaderBase __instance)
    {
        if (Look(__instance) is not null) __result = 0;
    }

    [ReliesOn("Vintagestory.GameContent.WeatherDataReaderBase", "updateAdjacentAndBlendWeatherData", "leaves the blend of the regions and the rain at the player in BlendedWeatherData.Ambient, which WeatherSystemClient hands the ambient manager as its weather modifier")]
    private static void Ambient(WeatherDataReaderBase __instance, WeatherSystemBase ___ws)
    {
        if (___ws is not WeatherSystemClient { WeatherDataAtPlayer: var atPlayer } client || atPlayer != __instance || client.OverridePrecipitation != null) return;
        if (Sky() is not { } sky || capi?.World.Player?.Entity is not { } player || sea is not { } weather || !weather.Map.Covers(player.Pos.X, player.Pos.Z)) return;
        var (perMetre, light) = AtPlayer(sky, weather, player.Pos);
        var ambient = __instance.BlendedWeatherData.Ambient;
        var shown = (float)sky.Shown(light);
        ambient.SceneBrightness.Set(shown, 1);
        ambient.FogBrightness.Set(shown, 1);
        ambient.CloudBrightness.Weight = 0;
        ambient.FlatFogDensity.Set(0, 0);
        ambient.FogDensity.Set(capi.Ambient.Base.FogDensity.Value + (float)perMetre, 1);
    }

    /// <summary>
    /// How much a metre of the air at the player dims what lies behind it, against the water at sea and against the game's
    /// own temperature of the air on land, and the share of the light that comes through the cloud over it: worked out once a second.
    /// </summary>
    private static (double PerMetre, double Light) AtPlayer(SkyLook sky, SeaWeatherSystem weather, EntityPos pos)
    {
        var second = capi!.ElapsedMilliseconds / 1000;
        if (second == atPlayer.Second) return (atPlayer.PerMetre, atPlayer.Light);
        var (x, z) = (pos.X, pos.Z);
        var ground = sky.IsSea(x, z) ? sky.WaterCelsius(x, z) : capi.World.BlockAccessor.GetClimateAt(pos.AsBlockPos, EnumGetClimateMode.NowValues).Temperature;
        atPlayer = (second, sky.ExtinctionPerMetre(x, z, ground, weather.Config.Air.SurfacePascals), sky.LightThrough(x, z));
        if (Changed(atPlayer.Light, logged.Light) || Changed(atPlayer.PerMetre, logged.PerMetre))
        {
            logged = (atPlayer.Light, atPlayer.PerMetre);
            weather.Log("sky at {0:0} {1:0}: {2:P0} of the light through the cloud, fog and rain {3:0.0000} a metre, {4:0} m to see, against {5:0.0} °C under the air", x, z,
                atPlayer.Light, atPlayer.PerMetre, Visibility(atPlayer.PerMetre), ground);
        }
        return (atPlayer.PerMetre, atPlayer.Light);
    }

    private static bool Changed(double now, double before) => Math.Abs(now - before) > LoggedChange * Math.Max(Math.Abs(before), LeastLoggedPerMetre);

    /// <summary>How far one sees through it: 3.912 over the extinction, a 2 percent contrast (Koschmieder).</summary>
    private static double Visibility(double perMetre) => perMetre > 0 ? KoschmiederContrast / perMetre : double.PositiveInfinity;

    private const double KoschmiederContrast = 3.912;

    private static string Described(TileLook look) =>
        look.Thickness <= 0 ? "clear" : $"{(look.Flat > 0 ? "a sheet" : "a heap")} {look.Thickness:0.00} thick, {look.Opacity:P0} opaque, {look.Brightness:0.00} bright below";

    /// <summary>What the sky over the player is drawn as, for <c>.sky</c>.</summary>
    public static string Describe()
    {
        if (Sky() is not { } sky || capi?.World.Player?.Entity is not { } player) return "No sky of ours: the sea map isn't running";
        var (x, z) = (player.Pos.X, player.Pos.Z);
        if (!sea!.Map.Covers(x, z)) return "No snapshot covers this place yet: vanilla's sky stands";
        var clouds = sea.Map.Sample(x, z).Clouds;
        var (perMetre, _) = AtPlayer(sky, sea, player.Pos);
        var storms = sea.Map.StormCloudAt(x, z, SkyLook.TileBlocks / 2.0);
        return $"storms: tower {storms.TowerMetres:0} m of {storms.TowerKgPerSquareMetre:0.0} kg/m², sheet of {storms.SheetKgPerSquareMetre:0.0} kg/m²; cloud: layer {clouds.LayerCover:P0} τ {clouds.LayerOpticalDepth:0.0}, cumulus {clouds.CumulusCover:P0} τ {clouds.CumulusOpticalDepth:0.0} {clouds.CumulusMetres:0} m deep; "
            + $"overhead {Described(sky.TileAt(x, z))}; light through {sky.LightThrough(x, z):P0}, shown {sky.Shown(sky.LightThrough(x, z)):0.00}; "
            + $"fog and rain {perMetre:0.00000} a metre, {Visibility(perMetre):0} m to see";
    }

    [ReliesOn("Vintagestory.GameContent.CloudRenderer", "CloudTick", "moves its tiles by windOffset, eased toward cloudSpeed, and blends each tile toward its look by cloudTileBlendSpeed a pass")]
    private static void HeldInPlace(CloudRenderer __instance, ref float ___cloudSpeedX, ref float ___cloudSpeedZ, ref int ___cloudTileBlendSpeed,
        Vintagestory.GameContent.CloudTilesState ___mainThreadState, Vintagestory.GameContent.CloudTilesState ___committedState)
    {
        if (sea == null) return;
        (___cloudSpeedX, ___cloudSpeedZ, __instance.windOffsetX, __instance.windOffsetZ) = (0, 0, 0, 0);
        (___mainThreadState.WindTileOffsetX, ___mainThreadState.WindTileOffsetZ, ___committedState.WindTileOffsetX, ___committedState.WindTileOffsetZ) = (0, 0, 0, 0);
        ___cloudTileBlendSpeed = BlendSpeed;
    }

    [ReliesOn("FluffyClouds.CloudRendererMap", "CloudTick", "moves its tiles by windOffset, eased toward cloudSpeed, and blends each tile toward its look by cloudTileBlendSpeed a pass")]
    private static void MapHeldInPlace(FluffyClouds.CloudRendererMap __instance, ref float ___cloudSpeedX, ref float ___cloudSpeedZ, ref int ___cloudTileBlendSpeed)
    {
        if (sea == null) return;
        (___cloudSpeedX, ___cloudSpeedZ, __instance.windOffsetX, __instance.windOffsetZ) = (0, 0, 0, 0);
        (__instance.mainThreadState.WindTileOffsetX, __instance.mainThreadState.WindTileOffsetZ, __instance.committedState.WindTileOffsetX,
            __instance.committedState.WindTileOffsetZ) = (0, 0, 0, 0);
        ___cloudTileBlendSpeed = BlendSpeed;
    }

    /// <summary>How far a tile moves toward its look in a pass, of vanilla's full scale of a short.</summary>
    private static int BlendSpeed => (int)Math.Ceiling(short.MaxValue * PassSeconds / sea!.Config.Sky.TileBlendSeconds);
}
