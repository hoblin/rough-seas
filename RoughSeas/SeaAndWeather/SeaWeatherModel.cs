using System;
using System.Collections.Generic;
using System.Linq;
using RoughSeas.Climate;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public class SeaWeatherModel
{
    private readonly SeaWeatherConfig config;
    private readonly PrevailingWinds prevailing;
    private readonly WorldClimate climate;
    private readonly OceanBasins basins;
    private readonly OceanCurrents currents;
    private readonly Showers showers;
    private readonly NormalizedSimplexNoise strengthNoise;
    private readonly NormalizedSimplexNoise veerNoise;
    private readonly double[] lags;
    private readonly Func<double, double, double, double> waterCelsius;
    private readonly double hoursPerYear;

    public SeaWeatherModel(long seed, SeaWeatherConfig config, WorldClimate climate, ClimateMap climateMap, OceanBasins basins, Func<double, double> latitude,
        double hoursPerDay, double hoursPerYear, double blockMetres, Func<double, double, double, double> waterCelsius, double freezingCelsius,
        Func<double, double, double, double>? seasonalCelsius = null)
    {
        this.waterCelsius = waterCelsius;
        this.config = config;
        this.hoursPerYear = hoursPerYear;
        lags = LagsOf(config);
        this.climate = climate;
        this.basins = basins;
        Globe = new Globe(latitude, blockMetres);
        prevailing = new PrevailingWinds(config.PrevailingWinds, latitude);
        currents = new OceanCurrents(config.Currents, freezingCelsius);
        Storms = new StormField(seed, config, climate, prevailing, basins.IsSea, hoursPerYear, blockMetres, seasonalCelsius);
        showers = new Showers(seed, config.Showers, climate);
        strengthNoise = NormalizedSimplexNoise.FromDefaultOctaves(2, 1, 0.5, seed + 41017);
        veerNoise = NormalizedSimplexNoise.FromDefaultOctaves(2, 1, 0.5, seed + 90121);
        Thermal = new ThermalPressure(config.Thermal, climateMap.Static, climateMap.Seasons, Globe, () => climateMap.SeasonOverride);
        Rising = new Rising(config.Air, climateMap.Static, Globe, (x, z, hours) => WindVector(x, z, hours));
        Air = new AirMass(config.Air, new ClimateSurface(climateMap, latitude, hoursPerDay, freezingCelsius), Globe, climateMap.Static.CellBlocks,
            WindVector, Rising.MetresPerSecond);
    }

    public Globe Globe { get; }

    public StormField Storms { get; }

    public ThermalPressure Thermal { get; }

    public Rising Rising { get; }

    public AirMass Air { get; }

    public double YearRel(double hours) => (hours / hoursPerYear % 1 + 1) % 1;

    public double AirWarmth(double x, double z, double hours) => Air.At(x, z, hours).WarmthCelsius;

    public double RainMmPerHour(double x, double z, double hours) => Air.RainMmPerHour(x, z, hours);

    public double AirCloudness(double x, double z, double hours)
    {
        var rain = RainMmPerHour(x, z, hours);
        var trace = config.Air.TraceRainMmPerHour;
        return rain >= trace ? 0.5 + Math.Min(1, rain / config.Air.HeavyRainMmPerHour) : 0.5 * rain / trace;
    }

    private (double X, double Z) WindVector(double x, double z, double hours)
    {
        var wind = Wind(x, z, hours);
        return (wind.X, wind.Z);
    }

    public void Forget()
    {
        Storms.Forget();
        Thermal.Forget();
        Air.Forget();
    }

    public WorldClimate Climate => climate;

    public (double Hours, double Mps)[] SustainedWinds(double x, double z, double hours, double windMps) =>
        TimeWeightedMeans(windMps, lags.Select(lag => (lag, Wind(x, z, hours - lag).Speed)), config.SeaBuildHours);

    private static double[] LagsOf(SeaWeatherConfig config)
    {
        var longest = config.SeaBuildHours.Max();
        return config.SeaBuildHours
            .Concat(Enumerable.Range(1, (int)(longest / config.SeaSampleHours)).Select(step => step * config.SeaSampleHours))
            .Where(lag => lag <= longest)
            .Distinct()
            .Order()
            .ToArray();
    }

    public static (double Hours, double Mps)[] TimeWeightedMeans(double nowMps, IEnumerable<(double Lag, double Mps)> past, IReadOnlyCollection<double> windows)
    {
        var (area, lastLag, lastMps) = (0.0, 0.0, nowMps);
        var means = new List<(double Hours, double Mps)>();
        foreach (var sample in past)
        {
            area += (sample.Lag - lastLag) * (lastMps + sample.Mps) / 2;
            (lastLag, lastMps) = (sample.Lag, sample.Mps);
            if (windows.Contains(sample.Lag)) means.Add((sample.Lag, area / sample.Lag));
        }
        return means.ToArray();
    }

    /// <summary>
    /// The rain here, on vanilla's scale for <c>WeatherSystemBase.GetRainCloudness</c>: clouds gather from 0 and rain
    /// falls above 0.5, its rainfall the excess.
    /// </summary>
    public double RainCloudness(double x, double z, double hours) =>
        Math.Max(Math.Max(showers.CloudnessAt(x, z, hours), StormCloudness(x, z, hours)), AirCloudness(x, z, hours));

    public double StormCloudness(double x, double z, double hours)
    {
        var storms = StormsAt(x, z, hours);
        return storms.Presence > 0 ? 0.5 * storms.Presence + storms.Rain : 0;
    }

    public static bool Rains(double cloudness) => cloudness > 0.5;

    public bool IsSea(double x, double z) => basins.IsSea(x, z);

    public SeaCurrent Current(double x, double z, double hours) =>
        currents.At(prevailing.LatitudeDegrees(z), prevailing.PolewardZ(z), basins.At(x, z), waterCelsius(x, z, hours));

    public WindSample Wind(double x, double z, double hours)
    {
        var storms = StormsAt(x, z, hours);
        var (backgroundX, backgroundZ) = Background(x, z, hours);
        var calm = 1 - storms.Presence;
        return storms with { X = backgroundX * calm + storms.X, Z = backgroundZ * calm + storms.Z };
    }

    public WindSample StormsAt(double x, double z, double hours)
    {
        double windX = 0, windZ = 0, presence = 0, rain = 0, strongest = 0;
        Storm? dominant = null;
        foreach (var storm in Storms.Near(x, z, hours))
        {
            var influence = storm.InfluenceAt(x, z, hours);
            if (influence.Presence <= 0) continue;
            windX += influence.WindX;
            windZ += influence.WindZ;
            presence += influence.Presence;
            rain = Math.Max(rain, influence.Rain);
            if (influence.Presence > strongest)
            {
                strongest = influence.Presence;
                dominant = storm;
            }
        }
        return new WindSample(windX, windZ, Math.Min(1, presence), rain, dominant);
    }

    public (double X, double Z) EverydayWind(double x, double z)
    {
        var (towardX, towardZ) = Compass.Toward(prevailing.TowardRadians(z));
        var mean = BackgroundMean(x, z);
        return (towardX * mean, towardZ * mean);
    }

    private double BackgroundMean(double x, double z)
    {
        var background = config.Background;
        var seaness = Math.Clamp(basins.At(x, z).ShoreBlocks / background.SeaRampBlocks, 0, 1);
        return background.LandMeanMps + (background.SeaMeanMps - background.LandMeanMps) * seaness;
    }

    private (double X, double Z) Background(double x, double z, double hours)
    {
        var background = config.Background;
        var nx = x / background.SpatialScale;
        var nz = z / background.SpatialScale;
        var nt = hours / background.TimeScaleHours;
        var mean = BackgroundMean(x, z);
        var speed = Math.Max(0, mean * (1 + background.SpreadFraction * (2 * strengthNoise.Noise(nx, nz, nt) - 1)));
        var veer = (2 * veerNoise.Noise(nx, nz, nt) - 1) * background.VeerDegrees * GameMath.DEG2RAD_DOUBLE;
        var (towardX, towardZ) = Compass.Toward(prevailing.TowardRadians(z) + veer);
        return (towardX * speed, towardZ * speed);
    }
}

/// <summary>Wind in m/s towards east (X) and south (Z), with the storms' combined presence, their rain and the strongest storm.</summary>
public readonly record struct WindSample(double X, double Z, double Presence, double Rain, Storm? Storm)
{
    public double Speed => Math.Sqrt(X * X + Z * Z);
}
