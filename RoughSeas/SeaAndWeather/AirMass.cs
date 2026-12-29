using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

public readonly record struct Surface(double Celsius, double Wetness, double SeaShare);

public interface IAirSurface
{
    Surface At(double x, double z, double hours);

    double UsualCelsius(double x, double z, double hours);
}

/// <param name="WarmthCelsius">The air's temperature less the place's usual one.</param>
/// <param name="Humidity">Specific humidity, kg of vapour a kg of air.</param>
public readonly record struct AirSample(double WarmthCelsius, double Humidity);

/// <summary>
/// The air mixed through the lowest kilometre, traced back along the wind: it takes the warmth and moisture of what it
/// crosses and rains its moisture out where it climbs a slope. Where winds meet it loses none, since the air that comes in
/// brings as much as the air that rises takes.
/// </summary>
/// <param name="climbing">How fast the ground lifts the air on its way, m/s.</param>
/// <param name="risingHere">All that lifts the air at a place, m/s, which its rain falls by.</param>
public class AirMass(AirConfig config, IAirSurface surface, IAirSurface here, Globe globe, int cellBlocks,
    Func<double, double, double, (double X, double Z)> wind, Func<double, double> surfaceRatio, Func<double, double, double, double> climbing,
    Func<double, double, double, double> risingHere)
{
    private const int CacheLimit = 16384;
    private const double SecondsPerHour = 3600;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), AirSample> traced = new(Environment.ProcessorCount, 0);

    public AirSample At(double x, double z, double hours)
    {
        var at = hours / config.StepHours;
        var slot = (long)Math.Floor(at);
        var later = at - slot;
        var before = Blended(x, z, slot);
        if (later == 0) return before;
        var after = Blended(x, z, slot + 1);
        return new AirSample(before.WarmthCelsius + (after.WarmthCelsius - before.WarmthCelsius) * later, before.Humidity + (after.Humidity - before.Humidity) * later);
    }

    public double RainMmPerHour(double x, double z, double hours)
    {
        var up = risingHere(x, z, hours);
        return up > 0 ? config.AirDensity * up * At(x, z, hours).Humidity * SecondsPerHour : 0;
    }

    public void Forget() => traced.Clear();

    private AirSample Blended(double x, double z, long slot)
    {
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        var (east, south) = (cellX - westX, cellZ - northZ);
        double warmth = 0, humidity = 0;
        for (var dz = 0; dz <= 1; dz++)
        for (var dx = 0; dx <= 1; dx++)
        {
            var weight = (dx == 0 ? 1 - east : east) * (dz == 0 ? 1 - south : south);
            if (weight == 0) continue;
            var sample = Traced(westX + dx, northZ + dz, slot);
            warmth += weight * sample.WarmthCelsius;
            humidity += weight * sample.Humidity;
        }
        return new AirSample(warmth, humidity);
    }

    private AirSample Traced(int cellX, int cellZ, long slot)
    {
        if (traced.TryGetValue((cellX, cellZ, slot), out var sample)) return sample;
        if (traced.Count > CacheLimit) traced.Clear();
        return traced.GetOrAdd((cellX, cellZ, slot), static (key, air) => air.Trace(key.X, key.Z, key.Slot), this);
    }

    private AirSample Trace(int cellX, int cellZ, long slot)
    {
        var step = config.StepHours;
        var seconds = step * SecondsPerHour;
        var blocks = globe.Blocks(seconds);
        var (x, z, hours) = ((cellX + 0.5) * cellBlocks, (cellZ + 0.5) * cellBlocks, slot * step);
        var usualHere = here.UsualCelsius(x, z, hours);
        var path = new List<(Surface Under, double Taken, double Up)>();
        var left = 1.0;
        for (var i = 0; i < config.MemoryHours / step && left > config.ForgottenShare; i++)
        {
            var (firstX, firstZ) = wind(x, z, hours);
            var (midX, midZ, midHours) = (x - firstX * blocks / 2, z - firstZ * blocks / 2, hours - step / 2);
            var (windX, windZ) = wind(midX, midZ, midHours);
            var under = surface.At(midX, midZ, midHours);
            var taken = 1 - Math.Exp(-Mixing(under, Math.Sqrt(windX * windX + windZ * windZ)) * seconds);
            path.Add((under, taken, climbing(midX, midZ, midHours)));
            left *= 1 - taken;
            (x, z, hours) = (x - windX * blocks, z - windZ * blocks, hours - step);
        }
        var air = surface.UsualCelsius(x, z, hours);
        var start = surface.At(x, z, hours);
        var humidity = Math.Min(Saturation(air), Available(start) * Saturation(start.Celsius));
        var drying = config.EntrainmentMps * (1 - config.FreeAirMoistureShare) / config.BoundaryLayerMetres;
        for (var i = path.Count - 1; i >= 0; i--)
        {
            var (under, taken, up) = path[i];
            air += taken * (under.Celsius - air);
            var uptake = -Math.Log(1 - taken) / seconds;
            var dried = drying * under.SeaShare;
            var settled = uptake * Available(under) * Saturation(under.Celsius) / (uptake + dried);
            humidity = settled + (humidity - settled) * Math.Exp(-(uptake + dried) * seconds);
            if (up > 0) humidity *= Math.Exp(-up * seconds / config.BoundaryLayerMetres);
        }
        return new AirSample(air - usualHere, Math.Min(humidity, Saturation(air)));
    }

    /// <summary>The share of itself the air gives way to what is under it in a second: over the sea by the bulk transfer in the 10 m wind, over land by the way it goes.</summary>
    private double Mixing(Surface under, double mps)
    {
        double Stirred(double wind) => Math.Sqrt(wind * wind + config.GustMps * config.GustMps);
        return under.SeaShare * config.SeaTransfer * Stirred(surfaceRatio(under.SeaShare) * mps) / config.BoundaryLayerMetres
               + (1 - under.SeaShare) * Stirred(mps) / (config.LandMixingKm * 1000);
    }

    private static double Available(Surface under) => under.SeaShare + (1 - under.SeaShare) * under.Wetness;

    public double Saturation(double celsius) => Moisture.Saturation(celsius, config.SurfacePascals);
}
