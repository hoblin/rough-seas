using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using OpenTK.Graphics.OpenGL;
using RoughSeas.Water;
using Vintagestory.Client;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;

namespace RoughSeas.Storms;

/// <summary>
/// Draws the <see cref="SeaSurface"/> in vanilla's water shaders, patched as text at anchors in vanilla's
/// <c>vertexwarp.vsh</c>, <c>chunkliquid.vsh</c> and <c>chunkliquid.fsh</c>, and wet ground in <c>chunkopaque.fsh</c> and
/// <c>chunktopsoil.fsh</c>. A patch goes into a program only when every anchor and declaration its code reads is there,
/// and one of vanilla's programs that fails to compile with one is rebuilt without it, so another mod's shaders never
/// leave it dead. Left out of <c>chunkliquid</c> at <see cref="Attach"/>, every patch comes out, it returns false, and the
/// sea is drawn as vanilla's.
/// </summary>
public static class SurfaceShader
{
    private const string HarmonyId = "roughseas.storms.surface";
    private const string LiquidPass = "chunkliquid";
    private const string VanillaWarp = "vec4 applyLiquidWarping(bool windAffected, vec4 worldPos, float div)";
    private const string RenamedWarp = "vec4 applyVanillaLiquidWarping(bool windAffected, vec4 worldPos, float div)";
    private const string RippleKept = "float seaRippleKept = 1.0;\n";
    private const string WaterRipple = "worldPos.y += waterWaveIntensity * gnoise(noisepos) / div;";
    private const string WindRipple = "worldPos.y += windWaveIntensity * gnoise(noisepos * 3.5) / (div * 4);";
    private const string AfterWarp = "vec4 applyVertexWarping(";
    private const string FaceNormal = "fragNormal = unpackNormal(renderFlags);";
    private const string TiltedNormal =
        "fragNormal = seaTilt(unpackNormal(renderFlags)); seaFoamCrest = seaCrest; seaFoamFold = seaFold; "
        + "seaFoamShare = seaShare; seaFoamBroken = seaBroken; seaFoamCrestTime = seaCrestTime; seaFoamBrokenAt = seaBrokenAt; seaFoamThickness = seaThickness; seaFoamTip = seaTip; seaFoamWorld = worldPos.xz + playerpos.xz; seaDebug = seaDebugValue;";
    private const string FragmentMain = "void main()";
    private const string BeforeFog = "texColor = applyFog(texColor, fogAmount);";
    private const string Foamed =
        "if (!isLava && fragNormal.y > 0.5) { texColor.a *= seaWaterOpacity(); float seaFoamAmount = seaFoamAt(); "
        + "vec3 seaFoamColor = mix(texColor.rgb, vec3(0.88, 0.92, 0.92) * clamp(bright * 1.3, 0.0, 1.0) * mix(1.0, shadowBright, 0.5), 0.75); "
        + "texColor.rgb = mix(texColor.rgb, seaFoamColor, seaFoamAmount); "
        + "texColor.a = mix(texColor.a, 0.95, seaFoamAmount * 0.8); }\n";
    private const string WavesUniform = "seaWaves";
    private const string FoamUniform = "seaFoam";
    private const string HeightMapSampler = "seaHeightMap";
    private const string WetUniform = "seaWet";
    private const string BeforeOpaqueLight = "outColor = applyFogAndShadowFromBrightness(texColor,";
    private const string BeforeTopsoilLight = "outColor = applyFogAndShadowWithNormal(outColor,";
    private static readonly (string Pass, string BeforeLight, string Shaded)[] WetPasses =
    [
        ("chunkopaque", BeforeOpaqueLight, "texColor"),
        ("chunktopsoil", BeforeTopsoilLight, "outColor"),
    ];
    private const string WavesPatch = "waves in vertexwarp.vsh";
    private const string WetSandPatch = "wet sand";
    private const string SurfacePatch = "the sea surface";
    private static readonly (string Type, string Name)[] TiltNeeds = [("vec4", "worldPos"), ("vec3", "playerpos"), ("int", "renderFlags")];
    private static readonly (string Type, string Name)[] FoamNeeds = [("vec4", "texColor"), ("bool", "isLava"), ("vec3", "fragNormal"), ("float", "bright"), ("float", "shadowBright")];
    private static readonly Regex Preamble = new(@"\A(?:[ \t]*(?:#version|#extension)[^\n]*\n)*", RegexOptions.Compiled);
    private static readonly HashSet<(string Pass, string Patch)> Refused = [];
    private static readonly HashSet<(string Pass, string Patch)> Injected = [];
    private static readonly HashSet<string> Failed = [];
    private static readonly Dictionary<ShaderProgramBase, BoundProgram> Bound = [];
    private static readonly AssetLocation WetSource = new("roughseas", "shaderincludes/seawet.fsh");
    private const double NoCaps = 10;
    private const double FoamClockSeconds = 3600;
    private static readonly AssetLocation VertexSource = new("roughseas", "shaderincludes/seasurface.vsh");
    private static readonly AssetLocation FragmentSource = new("roughseas", "shaderincludes/seafoam.fsh");

    private static Harmony? harmony;
    private static SeaSurface? surface;
    private static SurfaceField? field;
    private static LoadedTexture? heightMap;
    private static ICoreClientAPI? capi;
    private static ILogger? logger;
    private static int heightMapUnit;
    private static int[] shoreTextures = [];
    private static SurfField? shore;
    private static float[] uniforms = [];
    private static float[] shortUniforms = [];
    private static readonly HeightColours colours = new();
    private static bool rippleTamed;
    private static string vertexCode = "";
    private static string fragmentCode = "";
    private static string wetCode = "";
    private static double lensDepthRatio;
    private static double wetReflectance;
    private static double foamDecaySeconds;
    private static double waterAttenuation;
    private static double wallSlope;
    private static bool normalTilted;
    private static bool tessellatedRound;
    private static bool retrying;

    public static bool DrawWaves { get; set; } = true;

    public static bool DrawFoam { get; set; } = true;

    public static bool DrawShore { get; set; } = true;

    public static bool DrawReflection { get; set; } = true;

    public static bool DrawLag { get; set; } = true;

    public static bool DrawEnergy { get; set; } = true;

    public static HeightColours Colours => colours;

    public static bool Attach(SeaSurface waves, SurfaceField heights, double lensDepth, double wetShade, double attenuation, double foamDecay, double steepestShore, TessellationConfig tessellation, Action<string> log, ILogger warnings, ICoreClientAPI api)
    {
        (surface, field, capi, logger, lensDepthRatio, wetReflectance, waterAttenuation, foamDecaySeconds, wallSlope) = (waves, heights, api, warnings, lensDepth, wetShade, attenuation, foamDecay, steepestShore);
        Refused.Clear();
        heightMap = new LoadedTexture(api);
        heightMapUnit = GL.GetInteger(GetPName.MaxCombinedTextureImageUnits) - 1;
        shoreTextures = SurfField.Samplers.Select(_ => GL.GenTexture()).ToArray();
        uniforms = new float[waves.Trains.Slots * 4];
        shortUniforms = new float[waves.Trains.ShortSlots * 4];
        ReadSources(api);
        harmony = new Harmony(HarmonyId);
        SurfaceTessellation.Attach(harmony, tessellation, log, warnings);
        harmony.Patch(AccessTools.Method(typeof(ShaderRegistry), nameof(ShaderRegistry.ReloadShaders)),
            new HarmonyMethod(typeof(SurfaceShader), nameof(Reloading)), new HarmonyMethod(typeof(SurfaceShader), nameof(Reloaded)));
        harmony.Patch(AccessTools.Method(typeof(ShaderRegistry), "HandleIncludes"), postfix: new HarmonyMethod(typeof(SurfaceShader), nameof(Inject)));
        harmony.Patch(AccessTools.Method(typeof(ShaderProgram), nameof(ShaderProgram.Compile)), postfix: new HarmonyMethod(typeof(SurfaceShader), nameof(Compiled)));
        harmony.Patch(AccessTools.Method(typeof(ShaderProgramBase), nameof(ShaderProgramBase.Use)), postfix: new HarmonyMethod(typeof(SurfaceShader), nameof(Bind)));
        if (Compile(api)) return true;

        Detach();
        api.Shader.ReloadShaders();
        return false;
    }

    public static bool Reload()
    {
        if (capi == null) return false;
        capi.Assets.Reload(new AssetLocation(VertexSource.Domain, "shaderincludes/"));
        ReadSources(capi);
        return Compile(capi);
    }

    public static void Detach()
    {
        SurfaceTessellation.Detach();
        harmony?.UnpatchAll(HarmonyId);
        harmony = null;
        heightMap?.Dispose();
        foreach (var texture in shoreTextures) GL.DeleteTexture(texture);
        shoreTextures = [];
        Bound.Clear();
        (surface, field, heightMap, capi, shore) = (null, null, null, null, null);
    }

    public static void Upload()
    {
        if (capi == null || field == null || heightMap == null || field.Across == 0) return;
        heightMap.Width = heightMap.Height = field.Across;
        capi.Render.LoadOrUpdateTextureFromRgba(field.Pixels(), true, 1, ref heightMap);
        if (surface != null && capi.World.Player?.Entity is { } player) colours.Refresh(surface, field, player.CameraPos.X, player.CameraPos.Z);
    }

    public static void Upload(SurfField built)
    {
        if (shoreTextures.Length == 0) return;
        var layers = built.Layers;
        for (var i = 0; i < layers.Length; i++)
        {
            GL.BindTexture(TextureTarget.Texture2D, shoreTextures[i]);
            GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba32f, built.Size, built.Size, 0, PixelFormat.Rgba, PixelType.Float, layers[i]);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        }
        GL.BindTexture(TextureTarget.Texture2D, 0);
        shore = built;
    }

    public static string Samplers() => string.Join("\n", AccessTools.StaticFieldRefAccess<ShaderProgram[]>(typeof(ShaderRegistry), "shaderPrograms")
        .Where(program => program?.textureLocations.Count > 0)
        .Select(program => program.PassName + ": "
            + string.Join(", ", program.textureLocations.OrderBy(sampler => sampler.Value).Select(sampler => $"{sampler.Key} {sampler.Value}"))
            + (Active(program, HeightMapSampler) ? $"; {HeightMapSampler} {heightMapUnit}" : "")));

    private static bool Compile(ICoreClientAPI api)
    {
        api.Shader.ReloadShaders();
        return normalTilted && rippleTamed && Active(ShaderPrograms.Chunkliquid, WavesUniform) && Active(ShaderPrograms.Chunkliquid, FoamUniform);
    }

    private static void Reloading()
    {
        if (ShaderRegistry.SupressShaderAndBufferReloads) return;

        (normalTilted, rippleTamed, tessellatedRound) = (false, false, SurfaceTessellation.Drawn);
        Bound.Clear();
        Injected.Clear();
        Failed.Clear();
        SurfaceTessellation.Forget();
    }

    [ReliesOn("Vintagestory.Client.NoObf.ShaderRegistry", "ReloadShaders", "compiles every vanilla program anew before it returns, unless SupressShaderAndBufferReloads holds it back")]
    private static void Reloaded(ref bool __result)
    {
        if (retrying || ShaderRegistry.SupressShaderAndBufferReloads) return;

        retrying = true;
        try
        {
            while (AnotherRound()) ShaderRegistry.ReloadShaders();
        }
        finally
        {
            retrying = false;
        }
        foreach (var (wetPass, beforeLight, _) in WetPasses.Where(wet => !Injected.Contains((wet.Pass, WetSandPatch))))
        {
            Refuse(wetPass, WetSandPatch, $"its source has no '{beforeLight}'");
        }
        foreach (var pass in Failed) logger?.Warning("Shader program {0} fails to compile without Rough Seas' patches in it too", pass);
        __result = Failed.Count == 0;
    }

    private static bool AnotherRound()
    {
        if (tessellatedRound && !SurfaceTessellation.Drawn) return true;

        var blamed = Injected.Where(patch => Failed.Contains(patch.Pass)).ToArray();
        foreach (var (pass, patch) in blamed) Refuse(pass, patch, "its program failed to compile with it; the shader error is above");
        return blamed.Length > 0;
    }

    private static void Refuse(string pass, string patch, string why)
    {
        if (Refused.Add((pass, patch))) logger?.Warning("Rough Seas leaves {0} out of shader program {1}: {2}", patch, pass, why);
    }

    private static bool Fits(string pass, string patch, string source, (string Type, string Name)[] needs, params string[] anchors)
    {
        if (Refused.Contains((pass, patch))) return false;

        var missing = ShaderNeeds.Missing(source, needs, anchors);
        if (missing.Length == 0)
        {
            Injected.Add((pass, patch));
            return true;
        }
        Refuse(pass, patch, "its source has no " + string.Join(", ", missing));
        return false;
    }

    private static bool Active(ShaderProgramBase program, string uniform) =>
        program.uniformLocations.TryGetValue(uniform, out var location) && location >= 0;

    private static void ReadSources(ICoreClientAPI api)
    {
        vertexCode = api.Assets.Get(VertexSource).ToText()
            .Replace("SEA_SLOTS", surface!.Trains.Slots.ToString(CultureInfo.InvariantCulture))
            .Replace("SEA_SHORT", surface.Trains.ShortSlots.ToString(CultureInfo.InvariantCulture))
            .Replace("SEA_TRAIL_SECONDS", SeaSurface.TrailSeconds.ToString("0.0###", CultureInfo.InvariantCulture))
            .Replace("SEA_GRAVITY", WaveTheory.Gravity.ToString("0.0###", CultureInfo.InvariantCulture))
            .Replace("SEA_BORE_AMPLITUDE", WaveTheory.BoreAmplitude.ToString("0.0######", CultureInfo.InvariantCulture))
            .Replace("SEA_TWO_PERCENT", WaveTheory.TwoPercentRatio.ToString("0.0######", CultureInfo.InvariantCulture));
        fragmentCode = api.Assets.Get(FragmentSource).ToText()
            .Replace("SEA_ATTENUATION", waterAttenuation.ToString("0.0###", CultureInfo.InvariantCulture));
        wetCode = api.Assets.Get(WetSource).ToText();
    }

    [ReliesOn("Vintagestory.Client.NoObf.ShaderRegistry", "HandleIncludes", "returns the shader's whole source with its includes in place, which the anchors are matched against")]
    [ReliesOnText("shaderincludes/vertexwarp.vsh", VanillaWarp)]
    [ReliesOnText("shaderincludes/vertexwarp.vsh", AfterWarp)]
    [ReliesOnText("shaders/chunkliquid.vsh", FaceNormal)]
    [ReliesOnText("shaders/chunkliquid.fsh", FragmentMain)]
    [ReliesOnText("shaders/chunkliquid.fsh", BeforeFog)]
    [ReliesOnText("shaders/chunkopaque.fsh", BeforeOpaqueLight)]
    [ReliesOnText("shaders/chunktopsoil.fsh", BeforeTopsoilLight)]
    private static void Inject(ShaderProgram program, ref string __result)
    {
        var pass = program.PassName;
        if (__result.Contains(VanillaWarp) && !__result.Contains(RenamedWarp) && Fits(pass, WavesPatch, __result, [], AfterWarp))
        {
            rippleTamed |= __result.Contains(WaterRipple) && __result.Contains(WindRipple);
            __result = __result.Replace(VanillaWarp, RippleKept + RenamedWarp).Replace(AfterWarp, vertexCode + AfterWarp)
                .Replace(WaterRipple, "worldPos.y += seaRippleKept * waterWaveIntensity * gnoise(noisepos) / div;")
                .Replace(WindRipple, "worldPos.y += seaRippleKept * windWaveIntensity * gnoise(noisepos * 3.5) / (div * 4);");
        }
        foreach (var (wetPass, beforeLight, shaded) in WetPasses)
        {
            if (pass != wetPass || !__result.Contains(beforeLight) || __result.Contains(wetCode)
                || !Fits(pass, WetSandPatch, __result, [("vec3", "normal"), ("vec4", "worldPos"), ("vec4", shaded)])) continue;
            __result = __result.Insert(Preamble.Match(__result).Length, wetCode + "\n")
                .Replace(beforeLight, $"if (normal.y > 0.5) {shaded}.rgb *= seaWetShade(worldPos);\n" + beforeLight);
        }
        if (pass != LiquidPass) return;
        if (__result.Contains(FaceNormal) && Fits(pass, SurfacePatch, __result, TiltNeeds, RenamedWarp))
        {
            __result = __result.Replace(FaceNormal, TiltedNormal);
            normalTilted = true;
        }
        if (__result.Contains(BeforeFog) && !__result.Contains(fragmentCode) && Fits(pass, SurfacePatch, __result, FoamNeeds, FragmentMain))
        {
            __result = __result.Replace(FragmentMain, fragmentCode + FragmentMain).Replace(BeforeFog, Foamed + BeforeFog);
        }
        if (!Injected.Contains((pass, SurfacePatch)) || Refused.Contains((pass, SurfacePatch))) return;
        __result = HeightColours.Inject(__result, FragmentMain);
    }

    [ReliesOn("Vintagestory.Client.NoObf.ShaderProgram", "Compile", "returns whether every stage compiled and the program linked")]
    private static void Compiled(ShaderProgram __instance, bool __result)
    {
        if (!__result) Failed.Add(__instance.PassName);
        LocateSamplers(__instance);
        Bound.Remove(__instance);
    }

    [ReliesOn("Vintagestory.Client.NoObf.ShaderProgram", "collectUniformNames", "numbers samplers by a regex over the source, which a uniform with a precision qualifier escapes")]
    private static void LocateSamplers(ShaderProgram __instance)
    {
        foreach (var sampler in SurfField.Samplers.Prepend(HeightMapSampler))
        {
            var location = ScreenManager.Platform.GetUniformLocation(__instance, sampler);
            if (location >= 0) __instance.uniformLocations[sampler] = location;
        }
    }

    [ReliesOn("Vintagestory.Client.NoObf.ShaderProgramBase", "Use", "binds vanilla's samplers first, on units below the last ones ours take")]
    private static void Bind(ShaderProgramBase __instance)
    {
        if (surface == null || capi?.World.Player?.Entity is not { } player) return;
        if (!Bound.TryGetValue(__instance, out var bound)) Bound[__instance] = bound = new BoundProgram(__instance);
        if (!bound.Reads) return;
        if (field != null && heightMap is { TextureId: > 0 } && bound.HeightMap) __instance.BindTexture2D(HeightMapSampler, heightMap.TextureId, heightMapUnit);
        if (shore != null)
        {
            for (var i = 0; i < SurfField.Samplers.Length; i++)
            {
                if (bound.Shore[i]) __instance.BindTexture2D(SurfField.Samplers[i], shoreTextures[i], heightMapUnit - 1 - i);
            }
        }
        // Texture units are shared by every program, so textures go at every use; a program keeps its uniforms, so they go once a frame.
        if (bound.Frame == surface.Trains.Frame) return;
        bound.Frame = surface.Trains.Frame;
        if (bound.Waves)
        {
            if (DrawWaves) surface.Trains.WriteUniforms(player.CameraPos.X, player.CameraPos.Z, uniforms);
            else Array.Clear(uniforms);
            __instance.Uniforms4(WavesUniform, surface.Trains.Slots, uniforms);
            __instance.Uniform("seaSteepness", (float)surface.Trains.Steepness);
            if (DrawWaves) surface.Trains.WriteShortUniforms(player.CameraPos.X, player.CameraPos.Z, shortUniforms);
            else Array.Clear(shortUniforms);
            __instance.Uniforms4("seaShort", surface.Trains.ShortSlots, shortUniforms);
            __instance.Uniform("seaMesh", new Vec2f(SurfaceTessellation.ReachMetres, SurfaceTessellation.FinestSpacing));
            __instance.Uniform("seaTerms", new Vec3f(DrawReflection ? 1 : 0, DrawLag ? 1 : 0, DrawEnergy ? 1 : 0));
        }
        if (bound.Colours) colours.Bind(__instance, capi.World.SeaLevel - 1 + WaterColumn.StillLevel - player.CameraPos.Y);
        if (field != null && heightMap is { TextureId: > 0 } && bound.HeightMap)
        {
            __instance.Uniform("seaHeightArea", new Vec4f((float)(field.OriginX - player.CameraPos.X), (float)(field.OriginZ - player.CameraPos.Z),
                (float)field.SizeBlocks, (float)field.SizeBlocks));
        }
        if (shore != null && bound.ReadsShore)
        {
            __instance.Uniform("seaBedArea", new Vec4f((float)(shore.OriginX - player.CameraPos.X), (float)(shore.OriginZ - player.CameraPos.Z), shore.Size,
                (float)player.CameraPos.Y));
        }
        if (bound.SeaShore)
        {
            __instance.Uniform("seaShore", new Vec4f((float)surface.Waves.BreakingDepthRatio, surface.Trains.Dominant, shore != null && DrawShore ? 1 : 0, (float)surface.Waves.CrestRatio));
            __instance.Uniform("seaPlunging", new Vec2f((float)surface.Waves.PlungingIribarren.From, (float)surface.Waves.PlungingIribarren.To));
            __instance.Uniform("seaFoamDecay", DrawFoam ? (float)foamDecaySeconds : 0);
            __instance.Uniform("seaFaceSlope", (float)(shore?.FaceSlope ?? 0));
            __instance.Uniform("seaBedEdge", (float)(shore?.EdgeFadeBlocks ?? 1));
            __instance.Uniform("seaBoreSlope", (float)surface.BoreFrontSlope);
            __instance.Uniform("seaWallSlope", (float)wallSlope);
            var trains = surface.Trains;
            float Valid(int slot) => shore != null && slot < trains.Slots && shore.Holds(slot, trains.NumberX(slot), trains.NumberZ(slot)) ? 1 : 0;
            __instance.Uniform("seaLagValidA", new Vec4f(Valid(0), Valid(1), Valid(2), Valid(3)));
            __instance.Uniform("seaLagValidB", new Vec4f(Valid(4), Valid(5), Valid(6), Valid(7)));
        }
        if (bound.Wet)
        {
            __instance.Uniform(WetUniform, new Vec4f((float)surface.Trains.DominantPeriod, (float)lensDepthRatio, (float)wetReflectance, shore != null && DrawShore ? 1 : 0));
        }
        if (!bound.Foam) return;
        __instance.Uniform(FoamUniform, DrawFoam
            ? new Vec3f((float)Math.Min(surface.CapsFold, NoCaps), (float)surface.Foam.Streaks, (float)surface.Foam.Spray)
            : new Vec3f((float)NoCaps, 0, 0));
        __instance.Uniform("seaFoamClock", (float)(surface.Trains.Seconds % FoamClockSeconds));
        __instance.Uniform("seaWavesToward", new Vec2f((float)Math.Cos(surface.Trains.TowardRadians), (float)Math.Sin(surface.Trains.TowardRadians)));
    }

    private sealed class BoundProgram
    {
        public BoundProgram(ShaderProgramBase program)
        {
            Waves = Active(program, WavesUniform);
            HeightMap = Active(program, HeightMapSampler);
            Shore = SurfField.Samplers.Select(sampler => Active(program, sampler)).ToArray();
            ReadsShore = Shore.Any(reads => reads);
            SeaShore = Active(program, "seaShore");
            Wet = Active(program, WetUniform);
            Foam = Active(program, FoamUniform);
            Colours = program.HasUniform(HeightColours.Uniform);
            Reads = Waves || HeightMap || ReadsShore || SeaShore || Wet || Foam || Colours;
        }

        public bool Waves { get; }

        public bool HeightMap { get; }

        public bool[] Shore { get; }

        public bool ReadsShore { get; }

        public bool SeaShore { get; }

        public bool Wet { get; }

        public bool Foam { get; }

        public bool Colours { get; }

        public bool Reads { get; }

        public long Frame { get; set; } = -1;
    }
}
