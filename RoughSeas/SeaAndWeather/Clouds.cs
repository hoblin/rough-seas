using System;
using System.Collections.Generic;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The cloud over a place, in two parts: a field of shallow cumulus where thermals carry air past its cloud base, and the
/// layer of what the air holds at each height. Each part's cover is the share of the sky it hides, and its optical depth that of
/// a cloud in it.
/// </summary>
/// <param name="CumulusMetres">How deep a cumulus of the field stands.</param>
public readonly record struct CloudCover(double LayerCover, double LayerOpticalDepth, double CumulusCover, double CumulusOpticalDepth, double CumulusMetres)
{
    /// <summary>Its cover, and what is inside its clouds weighted by their cover, so that blending these blends the clouds and not clouds with clear air.</summary>
    public double[] Spread() =>
        [LayerCover, LayerCover * LayerOpticalDepth, CumulusCover, CumulusCover * CumulusOpticalDepth, CumulusCover * CumulusMetres];

    /// <summary>The cloud that values spread so stand for, after blending.</summary>
    public static CloudCover Gathered(ReadOnlySpan<double> spread) => new(spread[0], Inside(spread[1], spread[0]), spread[2], Inside(spread[3], spread[2]),
        Inside(spread[4], spread[2]));

    /// <summary>Clouds blended by their weights: each cover by its weight, and what is inside the clouds by their cover too.</summary>
    public static CloudCover Blended(ReadOnlySpan<(double Weight, CloudCover Clouds)> parts)
    {
        var (layer, layerDepth, cumulus, cumulusDepth, cumulusMetres, weight) = (0.0, 0.0, 0.0, 0.0, 0.0, 0.0);
        foreach (var (w, clouds) in parts)
        {
            layer += w * clouds.LayerCover;
            layerDepth += w * clouds.LayerCover * clouds.LayerOpticalDepth;
            cumulus += w * clouds.CumulusCover;
            cumulusDepth += w * clouds.CumulusCover * clouds.CumulusOpticalDepth;
            cumulusMetres += w * clouds.CumulusCover * clouds.CumulusMetres;
            weight += w;
        }
        if (weight <= 0) return default;
        return Gathered([layer / weight, layerDepth / weight, cumulus / weight, cumulusDepth / weight, cumulusMetres / weight]);
    }

    private static double Inside(double weighted, double cover) => cover > 1e-9 ? weighted / cover : 0;

    /// <summary>The share of the light from above that comes through it: the clear sky's all of it, a cloud's what its optical depth lets by.</summary>
    public double Transmits(CloudOptics optics) =>
        (1 - LayerCover + LayerCover * optics.Transmits(LayerOpticalDepth)) * (1 - CumulusCover + CumulusCover * optics.Transmits(CumulusOpticalDepth));

    /// <summary>The share of the sky some cloud hides, the two parts lying apart.</summary>
    public double Cover => 1 - (1 - LayerCover) * (1 - CumulusCover);
}

public class SkyConfig
{
    public CloudOptics Optics = new();
    public double CoverSteepness;
    public double CoverMidpoint;
    public double CondensateGrowth;
    public double CumulusCover;
    public double CumulusGenerationHours;
    public double LayerGenerationHours;
    public double LayerPatchTiles;
    public double TileBlendSeconds;
    public double FarSkySeconds;
    public double FogExtinctionPerKm;
    public double FogExtinctionPower;
    public double RainExtinctionPerKm;
    public double RainExtinctionPower;
}

public class CloudOptics
{
    public double LiquidRadiusMicrons;
    public double IceRadiusMicrons;
    public double Asymmetry;
    public double DisplayGamma;

    private const double WaterDensity = 1000;
    private const double IceDensity = 917;
    private const double MetresPerMicron = 1e-6;

    /// <summary>τ = 3 W / (2 ρ r_e) (Stephens 1978) of so much water, kg/m², as droplets or as ice.</summary>
    public double OpticalDepth(double kilograms, bool ice) =>
        3 * kilograms / (2 * (ice ? IceDensity * IceRadiusMicrons : WaterDensity * LiquidRadiusMicrons) * MetresPerMicron);

    /// <summary>The share of the light falling on a cloud that comes through below it, scattered: 1 / (1 + ¾ (1 − g) τ).</summary>
    public double Transmits(double opticalDepth) => 1 / (1 + 0.75 * (1 - Asymmetry) * opticalDepth);

    /// <summary>The share of the light it stops on the way straight through: 1 − e^(−τ).</summary>
    public static double Opacity(double opticalDepth) => 1 - Math.Exp(-opticalDepth);

    /// <summary>How bright light of so much of the full looks on screen: its sRGB value.</summary>
    public double Shown(double share) => Math.Pow(Math.Clamp(share, 0, 1), 1 / DisplayGamma);
}

/// <summary>
/// What an air condenses through the column over it: at each height, the share of it in cloud and the water held there,
/// from how near its water comes to saturation, as Wood and Field (2000) measured it from aircraft, in each level of the
/// upper air at the column's own temperature. The lower air under it, mixed dry up to its own cloud base, holds none.
/// </summary>
public class Clouds(SkyConfig config, Column column, AirLevels levels)
{
    private const double Rounding = 1e-9;

    /// <summary>The cloud over a place, given its air and, where thermals raise shallow cumulus, their sounding.</summary>
    public CloudCover Of(in AirState here, Sounding? cumulus = null)
    {
        var layer = new Overlap();
        var depth = 0.0;
        foreach (var level in Levels(here))
        {
            layer.Add(level.Share);
            depth += level.OpticalDepth;
        }
        var clouds = new CloudCover(layer.Cover, InCloud(depth, layer.Cover), 0, 0, 0);
        if (cumulus is not { } sounding) return clouds;
        return clouds with
        {
            CumulusCover = config.CumulusCover,
            CumulusOpticalDepth = config.Optics.OpticalDepth(sounding.CloudKgPerSquareMetre(here.Humidity), ice: sounding.BaseCelsius < 0),
            CumulusMetres = sounding.ElMetres - sounding.LclMetres
        };
    }

    /// <summary>The air at each step from the ground to the top of the levels: how near saturation its water comes, the share of it in cloud, and the optical depth of the water it holds there.</summary>
    public IEnumerable<CloudLevel> Levels(AirState here)
    {
        var step = column.StepMetres;
        var upper = here.Upper(levels);
        var foot = upper.FootMetres;
        for (var metres = step / 2; metres < foot; metres += step)
        {
            var (humidity, celsius, pascals) = Lifted(here, metres);
            yield return Level(metres, true, humidity, celsius, pascals, Math.Min(step, foot - metres + step / 2));
        }
        for (var level = upper.FootLevel; level < levels.Count; level++)
        {
            if (!upper.Owns(level)) continue;
            var pascals = upper.OwnMiddlePascals(level);
            var thick = upper.MetresAt(upper.TopPascals(level)) - upper.MetresAt(upper.OwnBottomPascals(level));
            var celsius = upper.KelvinAt(level, pascals) - Moisture.Kelvin;
            var liquidCelsius = celsius - Moisture.LatentHeat / Moisture.SpecificHeat * upper.CloudAt(level);
            yield return Level(upper.MetresAt(pascals), false, upper.HumidityAt(level) + upper.CloudAt(level), liquidCelsius, pascals, thick);
        }
    }

    private CloudLevel Level(double metres, bool low, double humidity, double celsius, double pascals, double thickMetres)
    {
        var (saturation, share, kgPerCubicMetre) = Condenses(config, humidity, celsius, pascals);
        if (low) return new CloudLevel(metres, low, celsius, saturation, 0, 0);
        return new CloudLevel(metres, low, celsius, saturation, share, config.Optics.OpticalDepth(kgPerCubicMetre * thickMetres, celsius < 0));
    }

    /// <summary>
    /// How air of this water and liquid-water temperature condenses: its water over saturation, the share of it in cloud,
    /// and the water its cloud holds, kg/m³ of the air, no less than what condenses beyond saturation. Water that condenses
    /// warms the air and so raises what it can hold: of the excess over saturation at the liquid-water temperature, only
    /// a_L = 1 / (1 + (L / c_p) ∂q_s/∂T) condenses (Smith 1990).
    /// </summary>
    /// <param name="liquid">Whether it condenses as droplets at any temperature, as fog does down to about −30 °C, rather than over ice below freezing.</param>
    public static (double Saturation, double Share, double KgPerCubicMetre) Condenses(SkyConfig config, double humidity, double celsius, double pascals, bool liquid = false)
    {
        Func<double, double, double> saturation = liquid ? Moisture.Saturation : Moisture.CloudSaturation;
        var saturated = saturation(celsius, pascals);
        var perKelvin = saturation(celsius + HalfKelvin, pascals) - saturation(celsius - HalfKelvin, pascals);
        var excess = Math.Max(0, humidity - saturated) / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * perKelvin);
        var ratio = Math.Min(humidity, saturated) / saturated + excess / saturated;
        var share = (1 + Math.Tanh(config.CoverSteepness * (ratio - config.CoverMidpoint))) / 2;
        var water = Math.Max(excess, -saturated * Math.Log(1 - Math.Min(share, 1 - Rounding)) / config.CondensateGrowth);
        return (ratio, share, pascals / (Moisture.DryGasConstant * (Moisture.Kelvin + celsius)) * water);
    }

    private const double HalfKelvin = 0.5;

    private static double InCloud(double depth, double cover) => cover > Rounding ? depth / cover : 0;

    /// <summary>The lower air at a height in it: its water and the temperature it has there, mixed dry.</summary>
    private (double Humidity, double Celsius, double Pascals) Lifted(in AirState here, double metres) =>
        (here.Humidity, here.WarmCelsius - Moisture.DryLapse * metres, column.Pascals(here.SurfacePascals, here.WarmCelsius, metres));

    /// <summary>Cloud at heights one over another: touching ones overlap as much as they can, ones with clear air between at random (Geleyn and Hollingsworth 1979).</summary>
    private sealed class Overlap
    {
        private double clear = 1;
        private double last;

        public double Cover => 1 - clear;

        public void Add(double share)
        {
            if (last >= 1 - Rounding) clear = 0;
            else clear *= (1 - Math.Max(share, last)) / (1 - last);
            last = share;
        }
    }
}

/// <param name="Low">Whether it is of the lower air.</param>
/// <param name="Saturation">Its water over what it holds saturated.</param>
public readonly record struct CloudLevel(double Metres, bool Low, double Celsius, double Saturation, double Share, double OpticalDepth);
