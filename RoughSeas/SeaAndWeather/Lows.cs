using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public readonly record struct LowsHere(double Pascals, double WindX, double WindZ, double Presence, Low? Storm, string? StormCode);

public class Lows
{
    private const int TileBlocks = 2048;
    private const int AreaBlocks = 32768;
    private const double WindowHours = 24;
    private const int CacheLimit = 20000;
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;
    private const double SecondsPerHour = 3600;

    private readonly LowsConfig config;
    private readonly long seed;
    private readonly Globe globe;
    private readonly ISurroundings around;
    private readonly Func<double, double, double, (double X, double Z)> steering;
    private readonly Func<double, double, double> seaShare;
    private readonly Func<double, double, double, double> ascent;
    private readonly double airDensity;
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Low?> born = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Hour), Low[]> nearTile = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Window), Low[]> inArea = new(Environment.ProcessorCount, 0);
    private Low[] staged = [];

    public Lows(LowsConfig config, long seed, Globe globe, ISurroundings around, Func<double, double, double, (double X, double Z)> steering,
        Func<double, double, double> seaShare, Func<double, double, double, double> ascent, double airDensity)
    {
        this.ascent = ascent;
        this.config = config;
        this.seed = seed;
        this.globe = globe;
        this.around = around;
        this.steering = steering;
        this.seaShare = seaShare;
        this.airDensity = airDensity;
    }

    public LowsHere At(double x, double z, double hours)
    {
        double pascals = 0, windX = 0, windZ = 0, presence = 0, strongest = 0;
        Low? storm = null;
        string? code = null;
        var coriolis = globe.Coriolis(z);
        var share = seaShare(x, z);
        var surface = config.Surface;
        var ratio = share * surface.SeaRatio + (1 - share) * surface.LandRatio;
        var inflow = (share * surface.SeaInflowDegrees + (1 - share) * surface.LandInflowDegrees) * GameMath.DEG2RAD_DOUBLE;
        foreach (var low in Near(x, z, hours))
        {
            if (!low.IsAlive(hours)) continue;
            var state = low.StateAt(hours);
            var shape = low.Shape(state, airDensity);
            var (dx, dz) = (globe.Metres(x - state.X), globe.Metres(z - state.Z));
            var metres = Math.Sqrt(dx * dx + dz * dz);
            if (metres >= shape.ReachMetres) continue;
            pascals += shape.Pascals(metres);
            var speed = ratio * shape.GradientWind(metres, coriolis, airDensity);
            if (metres > 1e-6 && speed > 0)
            {
                var (radialX, radialZ) = (dx / metres, dz / metres);
                var spin = (low.IsLow ? 1 : -1) * (coriolis >= 0 ? 1 : -1);
                var (tangentX, tangentZ) = (radialZ * spin, -radialX * spin);
                var inward = low.IsLow ? -1 : 1;
                windX += speed * (tangentX * Math.Cos(inflow) + inward * radialX * Math.Sin(inflow));
                windZ += speed * (tangentZ * Math.Cos(inflow) + inward * radialZ * Math.Sin(inflow));
            }
            if (low.IsLow && Name(low, state) is { } name)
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

    public StormName? Name(Low low, LowState state)
    {
        var peak = PeakMps(low, state, Math.Abs(globe.Coriolis(state.Z)), seaShare(state.X, state.Z));
        return config.Names.LastOrDefault(name => peak >= name.MinMps);
    }

    public double PeakMps(Low low, LowState state, double coriolis, double share)
    {
        var shape = low.Shape(state, airDensity);
        var ratio = share * config.Surface.SeaRatio + (1 - share) * config.Surface.LandRatio;
        var peak = 0.0;
        foreach (var metres in new[] { low.TightMetres, low.BroadMetres * 0.5, low.BroadMetres, low.BroadMetres * 2 })
        {
            peak = Math.Max(peak, shape.GradientWind(metres, coriolis, airDensity));
        }
        return ratio * peak;
    }

    public IEnumerable<Low> Alive(double x, double z, double hours, double range) =>
        Candidates(x, z, hours, hours, range).Where(low => low.IsAlive(hours)).Where(low =>
        {
            var state = low.StateAt(hours);
            return Math.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z)) <= range + globe.Blocks(low.ShapeAt(hours, airDensity).ReachMetres);
        });

    public IEnumerable<Low> Born(double x, double z, double fromHours, double toHours, double range) =>
        Candidates(x, z, fromHours, toHours, range).Where(low => low.BornHours >= fromHours && low.BornHours <= toHours).Distinct();

    public Low Stage(double x, double z, double hours, double broadPascals, double broadKm, double tightMps, double tightKm, bool isLow)
    {
        var steps = (int)Math.Ceiling(config.LongestLifeHours / config.StepHours);
        var state = new LowState(x, z, broadPascals, tightMps);
        var low = new Low
        {
            Key = (int.MinValue, staged.Length, 0),
            IsLow = isLow,
            BornHours = hours - steps / 2 * config.StepHours,
            StepHours = config.StepHours,
            BroadMetres = broadKm * 1000,
            TightMetres = tightKm * 1000,
            Peakedness = config.Peakedness,
            Track = Enumerable.Repeat(state, steps + 1).ToArray()
        };
        staged = [.. staged, low];
        Forget();
        return low;
    }

    public void Unstage(Low low)
    {
        staged = staged.Where(other => !ReferenceEquals(other, low)).ToArray();
        Forget();
    }

    public void Unstage()
    {
        staged = [];
        Forget();
    }

    public void Forget()
    {
        born.Clear();
        nearTile.Clear();
        inArea.Clear();
        around.Forget();
    }

    public Low[] Near(double x, double z, double hours)
    {
        var key = ((int)Math.Floor(x / TileBlocks), (int)Math.Floor(z / TileBlocks), (long)Math.Floor(hours));
        if (nearTile.TryGetValue(key, out var lows)) return lows;
        if (nearTile.Count > CacheLimit) nearTile.Clear();
        return nearTile.GetOrAdd(key, static (tile, field) => field.Reaching(tile.X, tile.Z, tile.Hour), this);
    }

    private Low[] Reaching(int tileX, int tileZ, long hour)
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

    private IEnumerable<Low> Candidates(double x, double z, double fromHours, double toHours, double range)
    {
        if (born.Count > CacheLimit) born.Clear();
        var cell = globe.Blocks(config.CellKm * 1000);
        var travel = globe.Blocks(config.FastestMps * config.LongestLifeHours * SecondsPerHour) + globe.Blocks(LargestReachMetres) + range;
        var firstSlot = (long)Math.Floor((fromHours - config.LongestLifeHours) / config.SlotHours);
        var lastSlot = (long)Math.Floor(toHours / config.SlotHours);
        for (var cellX = (int)Math.Floor((x - travel) / cell); cellX <= (int)Math.Floor((x + travel) / cell); cellX++)
        for (var cellZ = (int)Math.Floor((z - travel) / cell); cellZ <= (int)Math.Floor((z + travel) / cell); cellZ++)
        for (var slot = firstSlot; slot <= lastSlot; slot++)
        {
            var low = born.GetOrAdd((cellX, cellZ, slot), static (key, field) => field.Brew(key.X, key.Z, key.Slot), this);
            if (low != null) yield return low;
        }
        foreach (var low in staged) yield return low;
    }

    private double LargestReachMetres => 7 * config.WavelengthKm.Max * 1000 / (4 * Math.PI);

    private double SeedChance => config.SeedsPerMillionKm2PerDay * config.CellKm * config.CellKm / 1e6 * config.SlotHours / 24;

    private Low? Brew(int cellX, int cellZ, long slot)
    {
        var rand = new LCGRandom(seed + 104729);
        rand.InitPositionSeed(cellX, (int)slot, cellZ);
        if (rand.NextDouble() >= SeedChance) return null;
        var cell = globe.Blocks(config.CellKm * 1000);
        var x = (cellX + rand.NextDouble()) * cell;
        var z = (cellZ + rand.NextDouble()) * cell;
        var bornHours = (slot + rand.NextDouble()) * config.SlotHours;
        var isLow = rand.NextDouble() < 0.5;
        var wavelength = config.WavelengthKm.Lerp(rand.NextDouble()) * 1000;
        var tight = config.TightRadiusKm.Lerp(rand.NextDouble()) * 1000;
        var depth = config.SeedPascals.Lerp(rand.NextDouble());
        return Live((cellX, cellZ, slot), isLow, bornHours, x, z, wavelength, tight, depth);
    }

    public Low Live((int X, int Z, long Slot) key, bool isLow, double bornHours, double x, double z, double wavelengthMetres, double tightMetres, double depth)
    {
        var broadMetres = wavelengthMetres / (4 * Math.PI);
        var steps = (int)Math.Ceiling(config.LongestLifeHours / config.StepHours);
        var seconds = config.StepHours * SecondsPerHour;
        var track = new List<LowState> { new(x, z, depth, 0) };
        var (broad, tightMps, hours, matured) = (depth, 0.0, bornHours, false);
        var proto = new Low
        {
            Key = key, IsLow = isLow, BornHours = bornHours, StepHours = config.StepHours, BroadMetres = broadMetres, TightMetres = tightMetres,
            Peakedness = config.Peakedness, Track = []
        };
        for (var step = 0; step < steps && broad + proto.TightPascals(tightMps, airDensity) >= config.FillsBelowPascals; step++)
        {
            var here = around.At(x, z, hours);
            var coriolis = Math.Abs(globe.Coriolis(z));
            var kelvin = Kelvin + here.Celsius;
            var drag = here.SeaShare * config.SeaDrag + (1 - here.SeaShare) * config.LandDrag;
            var state = new LowState(x, z, broad, tightMps);
            var shape = proto.Shape(state, airDensity);
            var broadWind = shape with { TightPascals = 0 };
            var broadMps = broadWind.GradientWind(broadMetres, coriolis, airDensity);

            var growth = Eady.GrowthPerSecond(here.GradientCelsiusPerMetre, kelvin, coriolis, wavelengthMetres, config.BuoyancyFrequency, config.TropopauseMetres);
            var saturated = coriolis > 0 ? Gravity * here.GradientCelsiusPerMetre * config.TropopauseMetres / (coriolis * kelvin) : 0;
            var geostrophic = coriolis > 0 ? broad / broadMetres / (airDensity * coriolis) : double.PositiveInfinity;
            var room = saturated > 0 ? Math.Max(0, 1 - geostrophic * geostrophic / (8 * Math.PI * saturated * saturated)) : 0;
            matured |= room <= config.SaturatedRoom;
            broad *= Math.Exp(((matured ? -growth : growth * room) - drag * broadMps / config.TropopauseMetres) * seconds);

            if (isLow && here.SeaShare >= 0.5 && here.SeaCelsius >= config.GenesisCelsius && (tightMps > 0 || ascent(x, z, hours) > 0))
            {
                var potential = config.PotentialIntensity.At(here.SeaCelsius);
                var core = tightMps + broadMps;
                var gained = config.EnthalpyTransfer * core * core / config.WarmCoreMetres * (1 - tightMps * tightMps / (potential * potential)) * seconds;
                tightMps = Math.Clamp(tightMps + gained, 0, Math.Max(tightMps, potential));
            }
            else
            {
                tightMps /= 1 + drag * tightMps / config.TropopauseMetres * seconds;
            }

            var (driftX, driftZ) = Drift(x, z, hours, isLow);
            x += globe.Blocks(driftX * seconds);
            z += globe.Blocks(driftZ * seconds);
            hours += config.StepHours;
            track.Add(new LowState(x, z, broad, tightMps));
        }
        var lettingGo = (int)Math.Ceiling(config.LetGoHours / config.StepHours);
        if (track.Count > steps)
        {
            for (var step = 0; step < lettingGo && step < track.Count; step++)
            {
                var index = track.Count - 1 - step;
                var share = (double)step / lettingGo;
                track[index] = track[index] with { BroadPascals = track[index].BroadPascals * share, TightMps = track[index].TightMps * share };
            }
        }
        return proto with { Track = [.. track] };
    }

    private (double X, double Z) Drift(double x, double z, double hours, bool isLow)
    {
        var (steerX, steerZ) = steering(x, z, hours);
        var north = globe.NorthZ(z);
        var poleward = (globe.Northern(z) ? 1 : -1) * north;
        var west = north;
        var (betaX, betaZ) = (config.BetaDriftMps * Math.Sqrt(0.5) * west, config.BetaDriftMps * Math.Sqrt(0.5) * poleward * (isLow ? 1 : -1));
        var (driftX, driftZ) = (steerX + betaX, steerZ + betaZ);
        var speed = Math.Sqrt(driftX * driftX + driftZ * driftZ);
        return speed > config.FastestMps ? (driftX * config.FastestMps / speed, driftZ * config.FastestMps / speed) : (driftX, driftZ);
    }

}
