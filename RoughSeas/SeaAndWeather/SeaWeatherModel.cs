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
    private readonly Surroundings surroundings;
    private readonly Lattice coarse;
    private readonly CoarseSurface coarseSurface;
    private readonly Lattice steering;
    private readonly Rising backgroundRising;
    private readonly Lattice ascent;
    private readonly Lattice daytime;
    private readonly Lattice clouds;
    private readonly double[] lags;
    private readonly Func<double, double, double, double> waterCelsius;
    private readonly double hoursPerYear;
    private readonly double aloftMetres;

    public SeaWeatherModel(long seed, SeaWeatherConfig config, WorldClimate climate, ClimateMap climateMap, OceanBasins basins, Func<double, double> latitude,
        double hoursPerDay, double hoursPerYear, double blockMetres, Func<double, double, double, double> waterCelsius, double freezingCelsius,
        Func<double, double, double, double> seasonalCelsius, double mapSizeX, double centreZ, double polarEquatorBlocks,
        Func<double, double, double, double> daySwing)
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
        Zonal = new ZonalClimate(config.Belts, Globe, seasonalCelsius, hoursPerDay, mapSizeX, centreZ, polarEquatorBlocks);
        Layer = new BoundaryLayer(config.Lows, config.Air.BoundaryLayerMetres);
        Belts = new Belts(config.Belts, config.Lows, Layer, Zonal, hoursPerDay, air);
        Thermal = new ThermalPressure(config.Thermal, climateMap, Globe);
        surroundings = new Surroundings(config.Lows, climateMap, Globe, hoursPerDay, freezingCelsius, seasonalCelsius);
        steering = new Lattice(config.Lows.NodeBlocks, config.Air.StepHours, true, (x, z, hours) =>
        {
            var (steerX, steerZ) = Steering(x, z, hours);
            return [steerX, steerZ];
        });
        backgroundRising = new Rising(climateMap.Static, Globe, (_, _, _) => (0, 0),
            (x, z, hours) => Pressure!.BackgroundTransport(x, z, hours, surroundings.At(x, z, hours).SeaShare, config.Air.CoarseNodeBlocks / 2.0),
            config.Air.CoarseNodeBlocks / 2);
        ascent = new Lattice(config.Lows.NodeBlocks, config.Air.StepHours, true, (x, z, hours) => [BackgroundRising(x, z, hours)]);
        Lows = new Lows(config.Lows, seed, Globe, surroundings, (x, z, hours) => { var at = steering.At(x, z, hours); return (at[0], at[1]); },
            SeaShareAt, (x, z, hours) => ascent.At(x, z, hours)[0], (_, z, hours) => Belts.ShearMps(Globe.Degrees(z), hours), Layer, air);
        Pressure = new PressureField(config.Lows, Layer, Globe, Lows, BackgroundPascals, SeaShareAt, air);
        Rising = new Rising(climateMap.Static, Globe, Pressure.BoundaryLayer, Pressure.Transport, config.Air.DivergenceStepBlocks);
        var coarseRising = new Rising(climateMap.Static, Globe, Pressure.BoundaryLayer, Pressure.Transport, config.Air.CoarseNodeBlocks / 2);
        coarse = new Lattice(config.Air.CoarseNodeBlocks, config.Air.StepHours, true, (x, z, hours) =>
        {
            var (windX, windZ) = Pressure.BoundaryLayer(x, z, hours);
            var (aloftX, aloftZ) = AloftWind(x, z, hours);
            return [windX, windZ, coarseRising.Converging(x, z, hours), coarseRising.Lifted(x, z, hours), Upglide!.MetresPerSecond(x, z, hours), aloftX, aloftZ, Pascals(x, z, hours)];
        });
        var surface = new ClimateSurface(climateMap, latitude, hoursPerDay, freezingCelsius, (x, z) => Current(x, z, 0).WarmthCelsius ?? 0);
        coarseSurface = new CoarseSurface(surface, config.Air.CoarseNodeBlocks, hoursPerDay);
        Upglide = new Upglide(config.Lows.BuoyancyFrequency, -config.Air.RadiativeCoolingKelvinPerDay / 86400, Lows.FreeWind, surroundings,
            (z, hours) => Belts.Tropics(Globe.Degrees(z), hours));
        var column = new Column(config.Convection.Column);
        aloftMetres = MassMiddle(column, config.Air.SurfacePascals, config.Air.BoundaryLayerMetres, column.TropopauseMetres);
        var sea = new OpenSea(config.Air, config.Lows.Surface.Ratio);
        daytime = new Lattice(climateMap.Static.CellBlocks, 1, true, (x, z, hours) => [daySwing(x, z, hours)]);
        var ground = new Ground(config.Air, (x, z, hours) => daytime.At(x, z, hours)[0], (z, hours) => climateMap.Sun(latitude(z), hours / hoursPerDay));
        AirLevels = new AirLevels(column, config.Air.SigmaStep, config.Air.TopSigma, config.Air.Drops);
        Convection = new Convection(config.Convection, config.Air, column, AirLevels, (x, z, hours) => Air!.At(x, z, hours), sea, ground,
            seaShare: SeaShareAt,
            waterCelsius: (x, z, hours) => Current(x, z, hours).WaterCelsius,
            tropics: (z, hours) => Belts.Tropics(Globe.Degrees(z), hours),
            lift: RisingHere,
            steering: CellSteering);
        Air = new AirMass(config.Air, surface, coarseSurface, Globe, climateMap.Static.CellBlocks, (x, z, hours) =>
        {
            var at = coarse.At(x, z, hours);
            return new AirStep(x, z, hours, at[0], at[1], 0, default, at[2], at[3], at[4]) { SurfacePascals = at[7] };
        }, (x, z, hours) =>
        {
            var at = coarse.At(x, z, hours);
            return new AirStep(x, z, hours, at[5], at[6], 0, default, at[2], at[3], at[4]) { SurfacePascals = at[7] };
        }, sea, ground, new Sky(config.Air, column, (z, hours) => Belts.Tropics(Globe.Degrees(z), hours)), Convection, column, AirLevels);
        Clouds = new Clouds(config.Sky, config.Air, column, AirLevels);
        CloudNodeBlocks = climateMap.Static.CellBlocks / CloudNodesAnAirCell;
        clouds = new Lattice(CloudNodeBlocks, CloudSlotHours, true, (x, z, hours) =>
        {
            return CloudsHere(x, z, hours).Spread();
        });
        SmallStorms = new ConvectiveStorms(config.Convection, seed, Globe, new CellLife(config.Convection, config.Air, Globe, Convection));
    }

    public double RisingHere(double x, double z, double hours) => Rising.MetresPerSecond(x, z, hours) + Upglide.MetresPerSecond(x, z, hours);

    public Globe Globe { get; }

    public BoundaryLayer Layer { get; }

    public ZonalClimate Zonal { get; }

    public Belts Belts { get; }

    public ThermalPressure Thermal { get; }

    public Lows Lows { get; }

    public PressureField Pressure { get; }

    public Rising Rising { get; }

    public Upglide Upglide { get; }

    public AirMass Air { get; }

    public Convection Convection { get; }

    public ConvectiveStorms SmallStorms { get; }

    public Clouds Clouds { get; }

    public AirLevels AirLevels { get; }

    public CloudOptics CloudOptics => config.Sky.Optics;

    /// <summary>How far apart the large weather's cloud is worked out.</summary>
    public int CloudNodeBlocks { get; }

    /// <summary>The air is lived on cells of the static map and blended between them, so its cloud is worked out four times as finely and an hour at a time, and blended likewise.</summary>
    private const int CloudNodesAnAirCell = 4;
    private const double CloudSlotHours = 1;

    /// <summary>The cloud the large weather's air holds here, without the showers' and thunderstorms' own.</summary>
    public CloudCover CloudsAt(double x, double z, double hours)
    {
        return CloudCover.Gathered(clouds.At(x, z, hours));
    }

    private CloudCover CloudsHere(double x, double z, double hours)
    {
        return Clouds.Of(Air.At(x, z, hours), Convection.ShallowCumulus(x, z, hours));
    }

    public WorldClimate Climate => climate;

    public double YearRel(double hours) => (hours / hoursPerYear % 1 + 1) % 1;

    public double SeaShareAt(double x, double z) => climateMap.Static.SeaShareAt(x, z);

    public double BackgroundPascals(double x, double z, double hours) => Belts.Pascals(Globe.Degrees(z), hours) + Thermal.Pascals(x, z, YearRel(hours));

    public double Pascals(double x, double z, double hours) => config.Air.SurfacePascals + Pressure.Pascals(x, z, hours);

    public (double X, double Z) Steering(double x, double z, double hours)
    {
        var (steerX, steerZ) = Pressure.CoarseFree(x, z, hours, surroundings.At(x, z, hours).SeaShare, config.Lows.NodeBlocks / 2.0);
        var (thermalX, thermalZ) = ThermalWind(x, z, hours, config.Belts.SteeringMetres);
        return (steerX + thermalX, steerZ + thermalZ);
    }

    /// <summary>The wind a shower or a thunderstorm moves with: the free wind here, the lows' and highs' included, and the thermal wind up to the middle of the layer that steers it.</summary>
    public (double X, double Z) CellSteering(double x, double z, double hours)
    {
        var (freeX, freeZ) = Pressure.Free(x, z, hours);
        var (thermalX, thermalZ) = ThermalWind(x, z, hours, config.Convection.SteeringMetres);
        return (freeX + thermalX, freeZ + thermalZ);
    }

    /// <summary>
    /// The wind the upper air travels on: the free wind here, the lows' and highs' included, and the thermal wind up to the
    /// middle of its air by weight. A conscious simplification, to be checked against what players report after release:
    /// all the upper air rides this one wind, so the cloud ahead of a low runs ahead of it as it should, while the water
    /// that lies low in the upper air, and a deck at its foot, move faster than the wind of their own height would carry
    /// them. Each level on its own wind would need a life traced for each.
    /// </summary>
    public (double X, double Z) AloftWind(double x, double z, double hours)
    {
        var (freeX, freeZ) = Pressure.Free(x, z, hours);
        var (thermalX, thermalZ) = ThermalWind(x, z, hours, aloftMetres);
        return (freeX + thermalX, freeZ + thermalZ);
    }

    /// <summary>The mean height by weight of the air between two heights of the standard atmosphere (15 °C at the ground), ∫ z dp / Δp: a wind that grows evenly with height, as the thermal wind does, has its mean over that air there.</summary>
    private static double MassMiddle(Column column, double surfacePascals, double from, double to)
    {
        const double standardCelsius = 15;
        const double stepMetres = 10;
        var (weighted, weight) = (0.0, 0.0);
        for (var metres = from; metres < to; metres += stepMetres)
        {
            var pascals = column.Pascals(surfacePascals, standardCelsius, metres) - column.Pascals(surfacePascals, standardCelsius, Math.Min(to, metres + stepMetres));
            weighted += pascals * (metres + stepMetres / 2);
            weight += pascals;
        }
        return weighted / weight;
    }

    /// <summary>How much the wind changes from the ground to a height over the climate's temperature contrast; inside the Hadley cell, where the free air holds no contrast, nothing.</summary>
    private (double X, double Z) ThermalWind(double x, double z, double hours, double metres)
    {
        var here = surroundings.At(x, z, hours);
        var outside = 1 - Belts.Tropics(Globe.Degrees(z), hours);
        var coriolis = Globe.Coriolis(z);
        if (outside <= 0 || coriolis == 0) return (0, 0);
        var shear = outside * Gravity * metres / (coriolis * (Kelvin + here.Celsius));
        return (shear * here.GradientZ, -shear * here.GradientX);
    }

    public double BackgroundRising(double x, double z, double hours) => backgroundRising.Converging(x, z, hours);

    /// <summary>The air's temperature less the place's usual one: what the wind has brought, less the chill of a storm's outflow.</summary>
    public double AirWarmth(double x, double z, double hours) => Air.At(x, z, hours).WarmthCelsius - SmallStorms.At(x, z, hours).CoolingKelvin;

    private const double SecondsPerHour = 3600;

    /// <summary>The rain of the large weather here: what its cloud water grew into and the air under it didn't drink, over the last stretch of its way.</summary>
    public double LargeRainMmPerHour(double x, double z, double hours) =>
        Air.At(x, z, hours).RainingPerSecond * SecondsPerHour;

    /// <summary>The rain falling here: the large weather's and its showers' and thunderstorms'.</summary>
    public double RainMmPerHour(double x, double z, double hours) => LargeRainMmPerHour(x, z, hours) + SmallStorms.At(x, z, hours).RainMmPerHour;

    public void Forget()
    {
        Zonal.Forget();
        Belts.Forget();
        Thermal.Forget();
        Lows.Forget();
        SmallStorms.Forget();
        Pressure.Forget();
        coarse.Forget();
        coarseSurface.Forget();
        steering.Forget();
        ascent.Forget();
        daytime.Forget();
        clouds.Forget();
        Air.Forget();
    }

    /// <summary>The large weather's mean wind over each of <c>seaBuildHours</c> back from now.</summary>
    public (double Hours, double Mps)[] SustainedWinds(double x, double z, double hours) =>
        TimeWeightedMeans(LargeWind(x, z, hours).Speed, lags.Select(lag => (lag, LargeWind(x, z, hours - lag).Speed)), config.SeaBuildHours);

    /// <summary>The mean wind that blew the way it blows now, showers' and thunderstorms' gusts included, over each of <c>seaBuildHours</c> a storm lives.</summary>
    public (double Hours, double Mps)[] GustyWinds(double x, double z, double hours)
    {
        var now = Wind(x, z, hours);
        return TimeWeightedMeans(now.Speed, lags.TakeWhile(lag => lag <= config.Convection.LongestLifeHours).Select(lag => (lag, Wind(x, z, hours - lag).AlongMps(now))),
            config.SeaBuildHours);
    }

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

    public static bool Rains(double cloudness) => cloudness > 0.5;

    public bool IsSea(double x, double z) => basins.IsSea(x, z);

    public SeaCurrent Current(double x, double z, double hours) =>
        currents.At(Globe.Degrees(z), Globe.PolewardZ(z), basins.At(x, z), waterCelsius(x, z, hours));

    /// <summary>The wind at 10 m: the pressure field's and the gust fronts' of showers and thunderstorms.</summary>
    public WindSample Wind(double x, double z, double hours)
    {
        var wind = LargeWind(x, z, hours);
        var gusts = SmallStorms.At(x, z, hours);
        return wind with { X = wind.X + gusts.GustX, Z = wind.Z + gusts.GustZ };
    }

    /// <summary>The pressure field's wind alone, without the gusts of showers and thunderstorms.</summary>
    public WindSample LargeWind(double x, double z, double hours)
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

    /// <summary>How fast it blows the way another wind does; nothing from across or against it.</summary>
    public double AlongMps(WindSample other) => other.Speed > 0 ? Math.Max(0, (X * other.X + Z * other.Z) / other.Speed) : 0;
}
