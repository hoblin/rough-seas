using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

/// <summary>What lies under the air: how warm its land and its water are, how wet its ground, 0 to 1, and its share of sea.</summary>
public readonly record struct Surface(double LandCelsius, double WaterCelsius, double Wetness, double SeaShare)
{
    public double Celsius => SeaShare * WaterCelsius + (1 - SeaShare) * LandCelsius;
}

public interface IAirSurface
{
    Surface At(double x, double z, double hours);

    double UsualCelsius(double x, double z, double hours);
}

/// <summary>An air as it reached a place, before the storms and the rain it feeds there, blended with its neighbours: its two layers' own quantities, and the place's usual temperature.</summary>
/// <param name="FootMetres">Where the lower air ends and the upper begins: the lower air's cloud base.</param>
/// <param name="Levels">The upper air's vapour at each level, kg/kg; under its foot, the lower air's.</param>
/// <param name="RainedKgPerSquareMetre">The water it has rained on its way.</param>
public readonly record struct AirState(double Celsius, double DayKelvin, double Humidity, double AboveCelsius, double AloftKelvin, double FootMetres, double[] Levels,
    double RainedKgPerSquareMetre, double UsualCelsius)
{
    public double WarmCelsius => Celsius + DayKelvin;

    public double WarmthCelsius => Celsius - UsualCelsius;

    public LowerAir Lower() => new(Celsius, Humidity, DayKelvin);

    public UpperAir Upper(AirLevels levels) => new(levels, AboveCelsius, AloftKelvin, FootMetres, (double[])Levels.Clone());

    public static AirState Of(Air air)
    {
        var (lower, upper) = (air.Lower, air.Upper);
        var levels = upper.Humidities.ToArray();
        for (var level = 0; level < levels.Length && !upper.Owns(level); level++) levels[level] = lower.Humidity;
        return new AirState(lower.Celsius, lower.DayKelvin, lower.Humidity, upper.AboveCelsius, upper.AloftKelvin, upper.FootMetres, levels, 0, 0);
    }

    public static AirState operator *(double weight, AirState air)
    {
        var levels = new double[air.Levels.Length];
        for (var level = 0; level < levels.Length; level++) levels[level] = weight * air.Levels[level];
        return new(weight * air.Celsius, weight * air.DayKelvin, weight * air.Humidity, weight * air.AboveCelsius, weight * air.AloftKelvin,
            weight * air.FootMetres, levels, weight * air.RainedKgPerSquareMetre, weight * air.UsualCelsius);
    }

    public static AirState operator +(AirState a, AirState b)
    {
        if (a.Levels is null) return b;
        var levels = new double[a.Levels.Length];
        for (var level = 0; level < levels.Length; level++) levels[level] = a.Levels[level] + b.Levels[level];
        return new(a.Celsius + b.Celsius, a.DayKelvin + b.DayKelvin, a.Humidity + b.Humidity, a.AboveCelsius + b.AboveCelsius, a.AloftKelvin + b.AloftKelvin,
            a.FootMetres + b.FootMetres, levels, a.RainedKgPerSquareMetre + b.RainedKgPerSquareMetre, a.UsualCelsius + b.UsualCelsius);
    }
}

/// <summary>
/// The air over the world. The air at a place and hour began days ago where the wind brought it from, and has lived its
/// way since: carried by the wind, meeting the sea, the ground, the sky, its own rain and the storms that feed on it.
/// The same place and hour give the same air whoever asks.
/// </summary>
/// <param name="near">What lies under the last day of an air's way, cell by cell.</param>
/// <param name="wind">The wind that carries the air at a place and hour, and how it rises there.</param>
/// <param name="far">What lies under the rest of it, over a coarser grid.</param>
public class AirMass(AirConfig config, IAirSurface near, IAirSurface far, Globe globe, int cellBlocks, Func<double, double, double, AirStep> wind,
    OpenSea sea, Ground ground, Sky sky, Convection storms, Column column, AirLevels levels)
{
    private const int CacheLimit = 16384;
    private const double SecondsPerHour = 3600;
    private const double NearHours = 24;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), AirState> lived = new(Environment.ProcessorCount, 0);

    public AirState At(double x, double z, double hours)
    {
        var at = hours / config.StepHours;
        var slot = (long)Math.Floor(at);
        var later = at - slot;
        var before = Blended(x, z, slot);
        return later == 0 ? before : (1 - later) * before + later * Blended(x, z, slot + 1);
    }

    public void Forget() => lived.Clear();

    private AirState Blended(double x, double z, long slot)
    {
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        var (east, south) = (cellX - westX, cellZ - northZ);
        var blended = default(AirState);
        for (var dz = 0; dz <= 1; dz++)
        for (var dx = 0; dx <= 1; dx++)
        {
            var weight = (dx == 0 ? 1 - east : east) * (dz == 0 ? 1 - south : south);
            if (weight > 0) blended += weight * Lived(westX + dx, northZ + dz, slot);
        }
        return blended;
    }

    private AirState Lived(int cellX, int cellZ, long slot)
    {
        if (lived.TryGetValue((cellX, cellZ, slot), out var state)) return state;
        if (lived.Count > CacheLimit) lived.Clear();
        return lived.GetOrAdd((cellX, cellZ, slot), static (key, airs) => airs.Live(key.X, key.Z, key.Slot), this);
    }

    private AirState Live(int cellX, int cellZ, long slot)
    {
        var (x, z, hours) = ((cellX + 0.5) * cellBlocks, (cellZ + 0.5) * cellBlocks, slot * config.StepHours);
        var usual = near.UsualCelsius(x, z, hours);
        var steps = TraceBack(ref x, ref z, ref hours);
        var start = far.At(x, z, hours);
        var celsius = far.UsualCelsius(x, z, hours);
        var held = (start.SeaShare + (1 - start.SeaShare) * start.Wetness) * Moisture.Saturation(start.Celsius, config.SurfacePascals);
        var humidity = Math.Min(held, Moisture.Saturation(celsius, config.SurfacePascals));
        var lower = new LowerAir(celsius, humidity);
        var share = humidity / Moisture.Saturation(celsius, config.SurfacePascals);
        var air = new Air(lower, UpperAir.Start(levels, celsius, share, lower.Metres(config.SurfacePascals, levels.TopMetres)));
        var rain = new Rain(config, column);
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            var metres = air.Upper.FootMetres;
            sea.Meet(air.Lower, steps[i], metres);
            ground.Meet(air.Lower, steps[i], metres);
            sky.Meet(air, steps[i], rain);
            if (i == 0) break;
            storms.Meet(air, steps[i], rain);
            rain.Meet(air, steps[i]);
        }
        return AirState.Of(air) with { RainedKgPerSquareMetre = rain.Fallen, UsualCelsius = usual };
    }

    /// <summary>The way that brought an air here, latest stretch first, back to where what it carried from before no longer counts; leaves the place and hour it began at.</summary>
    private List<AirStep> TraceBack(ref double x, ref double z, ref double hours)
    {
        var length = config.StepHours;
        var blocks = globe.Blocks(length * SecondsPerHour);
        var steps = new List<AirStep>();
        var left = 1.0;
        for (var ago = 0.0; ago < config.MemoryHours && left > config.ForgottenShare; ago += length)
        {
            var first = wind(x, z, hours);
            var (midX, midZ, midHours) = (x - first.WindX * blocks / 2, z - first.WindZ * blocks / 2, hours - length / 2);
            var under = (ago < NearHours ? near : far).At(midX, midZ, midHours);
            var step = wind(midX, midZ, midHours) with { Seconds = length * SecondsPerHour, Under = under };
            steps.Add(step);
            left *= (1 - sea.Share(step)) * (1 - ground.Share(step));
            (x, z, hours) = (x - step.WindX * blocks, z - step.WindZ * blocks, hours - length);
        }
        return steps;
    }
}
