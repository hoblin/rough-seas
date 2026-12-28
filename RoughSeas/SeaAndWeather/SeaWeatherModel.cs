using System;
using System.Collections.Generic;
using System.Linq;
using RoughSeas.Climate;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public class SeaWeatherModel
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;

    private readonly SeaWeatherConfig config;
    private readonly WorldClimate climate;
    private readonly ClimateMap climateMap;
    private readonly OceanBasins basins;
    private readonly OceanCurrents currents;
    private readonly Showers showers;
    private readonly Surroundings surroundings;
    private readonly Lattice coarse;
    private readonly CoarseSurface coarseSurface;
    private readonly Lattice steering;
    private readonly Rising backgroundRising;
    private readonly Lattice ascent;
    private readonly double[] lags;
    private readonly Func<double, double, double, double> waterCelsius;
    private readonly double hoursPerYear;

    public SeaWeatherModel(long seed, SeaWeatherConfig config, WorldClimate climate, ClimateMap climateMap, OceanBasins basins, Func<double, double> latitude,
        double hoursPerDay, double hoursPerYear, double blockMetres, Func<double, double, double, double> waterCelsius, double freezingCelsius,
        Func<double, double, double, double> seasonalCelsius, double mapSizeX, double centreZ, double polarEquatorBlocks)
    {
        this.waterCelsius = waterCelsius;
        this.config = config;
        this.hoursPerYear = hoursPerYear;
        this.climate = climate;
        this.climateMap = climateMap;
        this.basins = basins;
        lags = LagsOf(config);
        Globe = new Globe(latitude, blockMetres);
        var air = config.Air.AirDensity;
        currents = new OceanCurrents(config.Currents, freezingCelsius);
        showers = new Showers(seed, config.Showers, climate);
        Zonal = new ZonalClimate(config.Belts, Globe, seasonalCelsius, hoursPerDay, mapSizeX, centreZ, polarEquatorBlocks);
        Belts = new Belts(config.Belts, config.Lows, Zonal, hoursPerDay, air);
        Thermal = new ThermalPressure(config.Thermal, climateMap.Static, climateMap.Seasons, Globe, () => climateMap.SeasonOverride);
        surroundings = new Surroundings(config.Lows, climateMap.Static, climateMap.Seasons, Globe, hoursPerDay, freezingCelsius, seasonalCelsius,
            () => climateMap.SeasonOverride, YearRel);
        steering = new Lattice(config.Lows.NodeBlocks, config.Air.StepHours, true, (x, z, hours) =>
        {
            var (steerX, steerZ) = Steering(x, z, hours);
            return [steerX, steerZ];
        });
        backgroundRising = new Rising(config.Air, climateMap.Static, Globe, (x, z, hours) =>
        {
            var share = surroundings.At(x, z, hours).SeaShare;
            var (windX, windZ) = Pressure!.CoarseBackground(x, z, hours, share, config.Air.CoarseNodeBlocks / 2.0);
            var ratio = config.Lows.Surface.Ratio(share);
            return (windX / ratio, windZ / ratio);
        }, config.Air.CoarseNodeBlocks / 2);
        ascent = new Lattice(config.Lows.NodeBlocks, config.Air.StepHours, true, (x, z, hours) => [BackgroundRising(x, z, hours)]);
        Lows = new Lows(config.Lows, seed, Globe, surroundings, (x, z, hours) => { var at = steering.At(x, z, hours); return (at[0], at[1]); },
            SeaShareAt, (x, z, hours) => ascent.At(x, z, hours)[0], (_, z, hours) => Belts.ShearMps(Globe.Degrees(z), hours), air);
        Pressure = new PressureField(config.Lows, Globe, Lows, BackgroundPascals, SeaShareAt, air);
        Rising = new Rising(config.Air, climateMap.Static, Globe, Pressure.BoundaryLayer, config.Air.DivergenceStepBlocks);
        var coarseRising = new Rising(config.Air, climateMap.Static, Globe, Pressure.BoundaryLayer, config.Air.CoarseNodeBlocks / 2);
        coarse = new Lattice(config.Air.CoarseNodeBlocks, config.Air.StepHours, true, (x, z, hours) =>
        {
            var wind = Pressure.At(x, z, hours);
            return [wind.X, wind.Z, coarseRising.Converging(x, z, hours)];
        });
        var surface = new ClimateSurface(climateMap, latitude, hoursPerDay, freezingCelsius);
        coarseSurface = new CoarseSurface(surface, config.Air.CoarseNodeBlocks, hoursPerDay);
        Upglide = new Upglide(Globe, config.Lows.BuoyancyFrequency, -config.Air.RadiativeCoolingKelvinPerDay / 86400, Pressure.BoundaryLayer,
            (x, z, hours) => surroundings.At(x, z, hours).Celsius + Air!.At(x, z, hours).WarmthCelsius, config.Air.CoarseNodeBlocks);
        Air = new AirMass(config.Air, coarseSurface, surface, Globe, climateMap.Static.CellBlocks,
            (x, z, hours) => { var wind = coarse.At(x, z, hours); return (wind[0], wind[1]); },
            (x, z, hours) => coarse.At(x, z, hours)[2], RisingHere);
    }

    public double RisingHere(double x, double z, double hours) => Rising.MetresPerSecond(x, z, hours) + Upglide.MetresPerSecond(x, z, hours);

    public Globe Globe { get; }

    public ZonalClimate Zonal { get; }

    public Belts Belts { get; }

    public ThermalPressure Thermal { get; }

    public Lows Lows { get; }

    public PressureField Pressure { get; }

    public Rising Rising { get; }

    public Upglide Upglide { get; }

    public AirMass Air { get; }

    public WorldClimate Climate => climate;

    public double YearRel(double hours) => (hours / hoursPerYear % 1 + 1) % 1;

    public double SeaShareAt(double x, double z) => climateMap.Static.SeaShareAt(x, z);

    public double BackgroundPascals(double x, double z, double hours) => Belts.Pascals(Globe.Degrees(z), hours) + Thermal.Pascals(x, z, YearRel(hours));

    public double Pascals(double x, double z, double hours) => config.Air.SurfacePascals + Pressure.Pascals(x, z, hours);

    public (double X, double Z) Steering(double x, double z, double hours)
    {
        var here = surroundings.At(x, z, hours);
        var share = here.SeaShare;
        var (steerX, steerZ) = Pressure.CoarseFree(x, z, hours, share, config.Lows.NodeBlocks / 2.0);
        var degrees = Math.Abs(Globe.Degrees(z));
        var hadley = Belts.HadleyDegrees(Globe.Degrees(z), hours);
        var outside = GameMath.SmoothStep(Math.Clamp((degrees - hadley) / config.Belts.WeakGradientEdgeDegrees, 0, 1));
        var coriolis = Globe.Coriolis(z);
        if (outside <= 0 || coriolis == 0) return (steerX, steerZ);
        var shear = outside * Gravity * config.Belts.SteeringMetres / (coriolis * (Kelvin + here.Celsius));
        return (steerX + shear * here.GradientZ, steerZ - shear * here.GradientX);
    }

    public double BackgroundRising(double x, double z, double hours) => backgroundRising.Converging(x, z, hours);

    public double AirWarmth(double x, double z, double hours) => Air.At(x, z, hours).WarmthCelsius;

    public double RainMmPerHour(double x, double z, double hours) => Air.RainMmPerHour(x, z, hours);

    public double AirCloudness(double x, double z, double hours)
    {
        var rain = RainMmPerHour(x, z, hours);
        var trace = config.Air.TraceRainMmPerHour;
        return rain >= trace ? 0.5 + Math.Min(1, rain / config.Air.HeavyRainMmPerHour) : 0.5 * rain / trace;
    }

    public void Forget()
    {
        Zonal.Forget();
        Belts.Forget();
        Thermal.Forget();
        Lows.Forget();
        Pressure.Forget();
        coarse.Forget();
        coarseSurface.Forget();
        steering.Forget();
        ascent.Forget();
        Air.Forget();
    }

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
    public double RainCloudness(double x, double z, double hours) => Math.Max(ShowerCloudness(x, z, hours), AirCloudness(x, z, hours));

    public double ShowerCloudness(double x, double z, double hours) => showers.CloudnessAt(x, z, hours);

    public static bool Rains(double cloudness) => cloudness > 0.5;

    public bool IsSea(double x, double z) => basins.IsSea(x, z);

    public SeaCurrent Current(double x, double z, double hours) =>
        currents.At(Globe.Degrees(z), Globe.PolewardZ(z), basins.At(x, z), waterCelsius(x, z, hours));

    public WindSample Wind(double x, double z, double hours)
    {
        var wind = Pressure.At(x, z, hours);
        return new WindSample(wind.X, wind.Z, wind.Presence, wind.Storm, wind.StormCode, wind.Pascals);
    }

    public WindSample StormsAt(double x, double z, double hours)
    {
        var lows = Lows.At(x, z, hours);
        return new WindSample(lows.WindX, lows.WindZ, lows.Presence, lows.Storm, lows.StormCode, lows.Pascals);
    }

    public (double X, double Z) EverydayWind(double x, double z, double hours) => Pressure.Background(x, z, hours);
}

/// <summary>Wind in m/s towards east (X) and south (Z), with the lows' presence, the storm here and its name, and the sea-level pressure departure in Pa.</summary>
public readonly record struct WindSample(double X, double Z, double Presence, Low? Storm, string? StormCode, double Pascals)
{
    public double Speed => Math.Sqrt(X * X + Z * Z);
}
