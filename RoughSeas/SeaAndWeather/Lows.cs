using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public readonly record struct LowsHere(double Pascals, double WindX, double WindZ, double Presence, Low? Storm, string? StormCode);

public class Lows
{
    private const int TileBlocks = 2048;
    private const int AreaBlocks = 32768;
    private const double WindowHours = 24;
    private const int CacheLimit = 20000;
    private const int BornLimit = 200000;
    private const double SecondsPerHour = 3600;

    private readonly LowsConfig config;
    private readonly long seed;
    private readonly Globe globe;
    private readonly ISurroundings around;
    private readonly Func<double, double, double> seaShare;
    private readonly LowLife life;
    private readonly BoundaryLayer layer;
    private readonly SystemWind wind;
    private readonly double airDensity;
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Lazy<PressureSystem?>> born = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Hour), PressureSystem[]> nearTile = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Window), PressureSystem[]> inArea = new(Environment.ProcessorCount, 0);
    private PressureSystem[] staged = [];
    private int brewed;

    public Lows(LowsConfig config, long seed, Globe globe, ISurroundings around, Func<double, double, double, (double X, double Z)> steering,
        Func<double, double, double> seaShare, Func<double, double, double, double> ascent, Func<double, double, double, double> shear, BoundaryLayer layer, double airDensity)
    {
        this.layer = layer;
        this.config = config;
        this.seed = seed;
        this.globe = globe;
        this.around = around;
        this.seaShare = seaShare;
        this.airDensity = airDensity;
        wind = new SystemWind(config, airDensity);
        life = new LowLife(config, globe, around, steering, ascent, shear, wind, airDensity);
    }

    public LowsHere At(double x, double z, double hours)
    {
        double pascals = 0, windX = 0, windZ = 0, presence = 0, strongest = 0;
        Low? storm = null;
        string? code = null;
        var coriolis = globe.Coriolis(z);
        var share = seaShare(x, z);
        foreach (var system in Near(x, z, hours))
        {
            if (!system.IsAlive(hours)) continue;
            var state = system.StateAt(hours);
            var shape = system.Shape(state, airDensity);
            var (dx, dz) = (globe.Metres(x - state.X), globe.Metres(z - state.Z));
            var metres = Math.Sqrt(dx * dx + dz * dz);
            if (metres >= shape.ReachMetres) continue;
            pascals += shape.Pascals(metres);
            var gradient = shape.GradientWind(metres, coriolis, airDensity);
            var speed = wind.SurfaceRatio(shape, metres, coriolis, gradient, share) * gradient;
            if (metres > 1e-6 && speed > 0)
            {
                var inflow = layer.InflowRadians(share, gradient, coriolis);
                var (radialX, radialZ) = (dx / metres, dz / metres);
                var spin = system.Sense * (coriolis >= 0 ? 1 : -1);
                var (tangentX, tangentZ) = (radialZ * spin, -radialX * spin);
                windX += speed * (tangentX * Math.Cos(inflow) - system.Sense * radialX * Math.Sin(inflow));
                windZ += speed * (tangentZ * Math.Cos(inflow) - system.Sense * radialZ * Math.Sin(inflow));
            }
            if (system is Low low && Name(low, state) is { } name)
            {
                var here = Math.Min(1, speed / config.Names[0].MinMps);
                presence = Math.Max(presence, here);
                if (here > strongest || storm == null)
                {
                    (strongest, storm, code) = (here, low, name.Code);
                }
            }
        }
        return new LowsHere(pascals, windX, windZ, presence, storm, code);
    }

    public (double X, double Z) FreeWind(double x, double z, double hours)
    {
        double windX = 0, windZ = 0;
        var coriolis = globe.Coriolis(z);
        foreach (var system in Near(x, z, hours))
        {
            if (!system.IsAlive(hours)) continue;
            var state = system.StateAt(hours);
            var shape = system.Shape(state, airDensity);
            var (dx, dz) = (globe.Metres(x - state.X), globe.Metres(z - state.Z));
            var metres = Math.Sqrt(dx * dx + dz * dz);
            if (metres >= shape.ReachMetres || metres <= 1e-6) continue;
            var speed = shape.GradientWind(metres, coriolis, airDensity);
            var spin = system.Sense * (coriolis >= 0 ? 1 : -1);
            windX += speed * dz / metres * spin;
            windZ -= speed * dx / metres * spin;
        }
        return (windX, windZ);
    }

    public StormName? Name(Low low, LowState state) => config.NameOf(state.PeakMps);

    public IEnumerable<PressureSystem> Alive(double x, double z, double hours, double range) =>
        Candidates(x, z, hours, hours, range).Where(low => low.IsAlive(hours)).Where(low =>
        {
            var state = low.StateAt(hours);
            return Math.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z)) <= range + globe.Blocks(low.ShapeAt(hours, airDensity).ReachMetres);
        });

    public IEnumerable<PressureSystem> Born(double x, double z, double fromHours, double toHours, double range) =>
        Candidates(x, z, fromHours, toHours, range).Where(low => low.BornHours >= fromHours && low.BornHours <= toHours).Distinct();

    public Low Stage(double x, double z, double hours, double peakMps, double radiusKm, bool warmCore)
    {
        const int halvings = 40;
        var (coriolis, share) = (Math.Abs(globe.Coriolis(z)), seaShare(x, z));
        double weakest = 0, strongest = warmCore ? peakMps / config.Surface.Ratio(share) * 2 : peakMps * peakMps * airDensity * 100;
        Low Standing(double strength)
        {
            var steps = (int)Math.Ceiling(config.LongestLifeHours / config.StepHours);
            var state = new LowState(x, z, warmCore ? 0 : strength, warmCore ? strength : 0, 0);
            var low = new Low
            {
                Key = (int.MinValue, staged.Length, 0), BornHours = hours - steps / 2 * config.StepHours, StepHours = config.StepHours,
                BroadMetres = (warmCore ? LowLife.BroadMetres((config.WavelengthKm.Min + config.WavelengthKm.Max) / 2 * 1000) : radiusKm * 1000),
                TightMetres = (warmCore ? radiusKm : (config.TightRadiusKm.Min + config.TightRadiusKm.Max) / 2) * 1000,
                Holland = config.Holland, Track = []
            };
            var peaked = state with { PeakMps = wind.PeakMps(low, state, coriolis, share) };
            return low with { Track = Enumerable.Repeat(peaked, steps + 1).ToArray() };
        }
        for (var i = 0; i < halvings; i++)
        {
            var middle = (weakest + strongest) / 2;
            if (Standing(middle).Track[0].PeakMps < peakMps) weakest = middle;
            else strongest = middle;
        }
        var standing = Standing(strongest);
        staged = [.. staged, standing];
        Forget();
        return standing;
    }

    public void Unstage()
    {
        staged = [];
        Forget();
    }

    public void Forget()
    {
        born.Clear();
        brewed = 0;
        nearTile.Clear();
        inArea.Clear();
        around.Forget();
    }

    public PressureSystem[] Near(double x, double z, double hours)
    {
        var key = ((int)Math.Floor(x / TileBlocks), (int)Math.Floor(z / TileBlocks), (long)Math.Floor(hours));
        if (nearTile.TryGetValue(key, out var lows)) return lows;
        if (nearTile.Count > CacheLimit) nearTile.Clear();
        return nearTile.GetOrAdd(key, static (tile, field) => field.Reaching(tile.X, tile.Z, tile.Hour), this);
    }

    private PressureSystem[] Reaching(int tileX, int tileZ, long hour)
    {
        var (middleX, middleZ) = ((tileX + 0.5) * TileBlocks, (tileZ + 0.5) * TileBlocks);
        var area = ((int)Math.Floor(middleX / AreaBlocks), (int)Math.Floor(middleZ / AreaBlocks), (long)Math.Floor(hour / WindowHours));
        if (!inArea.TryGetValue(area, out var candidates))
        {
            if (inArea.Count > CacheLimit) inArea.Clear();
            candidates = inArea.GetOrAdd(area, static (key, field) =>
            {
                var from = key.Window * WindowHours;
                return field.Candidates((key.X + 0.5) * AreaBlocks, (key.Z + 0.5) * AreaBlocks, from, from + WindowHours, AreaBlocks * Math.Sqrt(0.5)).Distinct().ToArray();
            }, this);
        }
        var half = TileBlocks * Math.Sqrt(0.5);
        return candidates.Where(low =>
        {
            if (hour + 1 < low.BornHours || hour > low.DiesHours) return false;
            return Enumerable.Range(0, 2).Any(end =>
            {
                var state = low.StateAt(hour + end);
                var reach = globe.Blocks(low.Shape(state, airDensity).ReachMetres) + half + globe.Blocks(config.FastestMps * SecondsPerHour);
                return Math.Sqrt((state.X - middleX) * (state.X - middleX) + (state.Z - middleZ) * (state.Z - middleZ)) <= reach;
            });
        }).ToArray();
    }

    private IEnumerable<PressureSystem> Candidates(double x, double z, double fromHours, double toHours, double range)
    {
        var cell = globe.Blocks(config.CellKm * 1000);
        var firstSlot = (long)Math.Floor((fromHours - config.LongestLifeHours) / config.SlotHours);
        var lastSlot = (long)Math.Floor(toHours / config.SlotHours);
        if (Volatile.Read(ref brewed) > BornLimit) ForgetBornBefore(firstSlot);
        for (var slot = firstSlot; slot <= lastSlot; slot++)
        {
            var age = Math.Clamp(toHours - slot * config.SlotHours, 0, config.LongestLifeHours);
            var travel = globe.Blocks(config.FastestMps * age * SecondsPerHour) + globe.Blocks(LargestReachMetres) + range;
            for (var cellX = (int)Math.Floor((x - travel) / cell); cellX <= (int)Math.Floor((x + travel) / cell); cellX++)
            for (var cellZ = (int)Math.Floor((z - travel) / cell); cellZ <= (int)Math.Floor((z + travel) / cell); cellZ++)
            {
                var low = born.GetOrAdd((cellX, cellZ, slot), static (key, field) =>
                {
                    Interlocked.Increment(ref field.brewed);
                    return new Lazy<PressureSystem?>(() => field.Brew(key.X, key.Z, key.Slot));
                }, this).Value;
                if (low != null) yield return low;
            }
        }
        foreach (var low in staged) yield return low;
    }

    private void ForgetBornBefore(long slot)
    {
        foreach (var key in born.Keys)
        {
            if (key.Slot < slot && born.TryRemove(key, out _)) Interlocked.Decrement(ref brewed);
        }
    }

    private double LargestReachMetres => new VortexShape(1, LowLife.BroadMetres(config.WavelengthKm.Max * 1000), 0, 1, 1, 1).ReachMetres;

    private double SeedChance => config.SeedsPerMillionKm2PerDay * config.CellKm * config.CellKm / 1e6 * config.SlotHours / 24;

    private PressureSystem? Brew(int cellX, int cellZ, long slot)
    {
        var rand = new LCGRandom(seed + 104729);
        rand.InitPositionSeed(cellX, (int)slot, cellZ);
        if (rand.NextDouble() >= SeedChance) return null;
        var cell = globe.Blocks(config.CellKm * 1000);
        var x = (cellX + rand.NextDouble()) * cell;
        var z = (cellZ + rand.NextDouble()) * cell;
        var bornHours = (slot + rand.NextDouble()) * config.SlotHours;
        var isLow = rand.NextDouble() < config.LowShare;
        var wavelength = config.WavelengthKm.Lerp(rand.NextDouble()) * 1000;
        var tight = config.TightRadiusKm.Lerp(rand.NextDouble()) * 1000;
        var depth = config.SeedPascals.Lerp(rand.NextDouble());
        var key = (cellX, cellZ, slot);
        return isLow ? life.Live(life.Seed<Low>(key, bornHours, wavelength, tight), x, z, wavelength, depth) : life.Live(life.Seed<High>(key, bornHours, wavelength, tight), x, z, wavelength, depth);
    }


}
