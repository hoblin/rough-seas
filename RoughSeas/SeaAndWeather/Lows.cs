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
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;
    private const double SecondsPerHour = 3600;
    private const double FadedMps = 1;

    private readonly LowsConfig config;
    private readonly long seed;
    private readonly Globe globe;
    private readonly ISurroundings around;
    private readonly Func<double, double, double, (double X, double Z)> steering;
    private readonly Func<double, double, double> seaShare;
    private readonly Func<double, double, double, double> ascent;
    private readonly Func<double, double, double, double> shear;
    private readonly double airDensity;
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Lazy<PressureSystem?>> born = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Hour), PressureSystem[]> nearTile = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Window), PressureSystem[]> inArea = new(Environment.ProcessorCount, 0);
    private PressureSystem[] staged = [];
    private int brewed;

    public Lows(LowsConfig config, long seed, Globe globe, ISurroundings around, Func<double, double, double, (double X, double Z)> steering,
        Func<double, double, double> seaShare, Func<double, double, double, double> ascent, Func<double, double, double, double> shear, double airDensity)
    {
        this.ascent = ascent;
        this.shear = shear;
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
        var inflow = surface.InflowRadians(share);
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
            var speed = SurfaceRatio(shape, metres, coriolis, gradient, share) * gradient;
            if (metres > 1e-6 && speed > 0)
            {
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

    public StormName? Name(Low low, LowState state) => config.NameOf(state.PeakMps);

    public double PeakMps(PressureSystem system, LowState state, double coriolis, double share)
    {
        var shape = system.Shape(state, airDensity);
        var peak = 0.0;
        foreach (var metres in new[] { system.TightMetres, system.BroadMetres * 0.5, system.BroadMetres, system.BroadMetres * 2 })
        {
            var gradient = shape.GradientWind(metres, coriolis, airDensity);
            peak = Math.Max(peak, SurfaceRatio(shape, metres, coriolis, gradient, share) * gradient);
        }
        return peak;
    }

    private double SurfaceRatio(VortexShape shape, double metres, double coriolis, double gradient, double share)
    {
        var ratio = config.Surface.Ratio(share);
        if (shape.TightPascals <= 0 || gradient <= 0) return ratio;
        var broad = (shape with { TightPascals = 0 }).GradientWind(metres, coriolis, airDensity);
        var core = Math.Clamp(1 - broad / gradient, 0, 1);
        return ratio + share * core * (config.WarmCore.EyewallRatio - config.Surface.SeaRatio);
    }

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
                BroadMetres = (warmCore ? BroadMetres((config.WavelengthKm.Min + config.WavelengthKm.Max) / 2 * 1000) : radiusKm * 1000),
                TightMetres = (warmCore ? radiusKm : (config.TightRadiusKm.Min + config.TightRadiusKm.Max) / 2) * 1000,
                Holland = config.Holland, Track = []
            };
            var peaked = state with { PeakMps = PeakMps(low, state, coriolis, share) };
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

    private double LargestReachMetres => new VortexShape(1, BroadMetres(config.WavelengthKm.Max * 1000), 0, 1, 1, 1).ReachMetres;

    public static double BroadMetres(double wavelengthMetres) => wavelengthMetres / (4 * Math.PI);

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
        return isLow ? Live(Seed<Low>(key, bornHours, wavelength, tight), x, z, wavelength, depth) : Live(Seed<High>(key, bornHours, wavelength, tight), x, z, wavelength, depth);
    }

    public T Seed<T>((int X, int Z, long Slot) key, double bornHours, double wavelengthMetres, double tightMetres) where T : PressureSystem, new() => new()
    {
        Key = key, BornHours = bornHours, StepHours = config.StepHours, BroadMetres = BroadMetres(wavelengthMetres), TightMetres = tightMetres, Holland = config.Holland
    };

    public T Live<T>(T proto, double x, double z, double wavelengthMetres, double depth) where T : PressureSystem
    {
        var broadMetres = proto.BroadMetres;
        var steps = (int)Math.Ceiling(config.LongestLifeHours / config.StepHours);
        var seconds = config.StepHours * SecondsPerHour;
        var track = new List<LowState> { new(x, z, depth, 0, 0) };
        var (broad, tightMps, moisture, hours, matured) = (depth, 0.0, 0.0, proto.BornHours, false);
        for (var step = 0; step < steps && broad + proto.TightPascals(tightMps, airDensity) >= config.FillsBelowPascals; step++)
        {
            var here = around.At(x, z, hours);
            var coriolis = Math.Abs(globe.Coriolis(z));
            var kelvin = Kelvin + here.Celsius;
            var ratio = config.Surface.Ratio(here.SeaShare);
            var drag = (here.SeaShare * config.SeaDrag + (1 - here.SeaShare) * config.LandDrag) * ratio * ratio / config.TropopauseMetres;
            var state = new LowState(x, z, broad, tightMps, 0);
            var shape = proto.Shape(state, airDensity);
            var broadWind = shape with { TightPascals = 0 };
            var broadMps = broadWind.GradientWind(broadMetres, coriolis, airDensity);

            var growth = Eady.GrowthPerSecond(here.GradientCelsiusPerMetre, kelvin, coriolis, wavelengthMetres, config.BuoyancyFrequency, config.TropopauseMetres);
            var saturated = coriolis > 0 ? Gravity * here.GradientCelsiusPerMetre * config.TropopauseMetres / (coriolis * kelvin) : 0;
            var geostrophic = coriolis > 0 ? broad / broadMetres / (airDensity * coriolis) : double.PositiveInfinity;
            var contrastRoom = saturated > 0 ? Math.Max(0, 1 - geostrophic * geostrophic / (8 * Math.PI * saturated * saturated / 3)) : 0;
            var room = proto.Room(contrastRoom, broad, coriolis, airDensity);
            matured |= room <= config.SaturatedRoom;
            broad *= Math.Exp(((matured ? -growth : growth * room) - drag * broadMps) * seconds);
            if (proto.HoldsAWarmCore) (tightMps, moisture) = WarmCore(tightMps, moisture, here, x, z, hours, seconds);

            var (driftX, driftZ) = Drift(x, z, hours, proto.Sense);
            x += globe.Blocks(driftX * seconds);
            z += globe.Blocks(driftZ * seconds);
            hours += config.StepHours;
            var next = new LowState(x, z, broad, tightMps, 0);
            track.Add(next with { PeakMps = PeakMps(proto, next, Math.Abs(globe.Coriolis(z)), around.At(x, z, hours).SeaShare) });
        }
        var lettingGo = (int)Math.Ceiling(config.LetGoHours / config.StepHours);
        if (track.Count > steps)
        {
            for (var step = 0; step < lettingGo && step < track.Count; step++)
            {
                var index = track.Count - 1 - step;
                var share = (double)step / lettingGo;
                var faded = track[index] with { BroadPascals = track[index].BroadPascals * share, TightMps = track[index].TightMps * share };
                track[index] = faded with { PeakMps = PeakMps(proto, faded, Math.Abs(globe.Coriolis(faded.Z)), around.At(faded.X, faded.Z, proto.BornHours + index * config.StepHours).SeaShare) };
            }
        }
        return proto with { Track = [.. track] };
    }

    private (double Mps, double Moisture) WarmCore(double gradientMps, double moisture, Around here, double x, double z, double hours, double seconds)
    {
        var law = config.WarmCore;
        var overSea = here.SeaShare >= config.SeaShareForWarmCore;
        if (gradientMps <= 0)
        {
            var forming = overSea && here.SeaCelsius >= config.GenesisCelsius && Math.Abs(globe.Degrees(z)) >= config.GenesisLatitudeDegrees && ascent(x, z, hours) > 0;
            if (!forming) return (0, 0);
            moisture = law.SeedMoisture;
        }
        var potential = overSea ? config.PotentialIntensity.At(here.SeaCelsius) : 0;
        var sheared = shear(x, z, hours);
        var mps = gradientMps * law.EyewallRatio;
        for (var done = 0.0; done < seconds; done += law.SubstepSeconds)
        {
            var dt = Math.Min(law.SubstepSeconds, seconds - done);
            var cubed = moisture * moisture * moisture;
            var gain = law.Rate * (law.Beta * potential * potential * cubed - (1 - law.Gamma * cubed) * mps * mps);
            var moistening = law.Rate * ((1 - moisture) * mps - law.Ventilation * sheared * moisture);
            mps = Math.Max(0, mps + gain * dt);
            moisture = Math.Clamp(moisture + moistening * dt, 0, 1);
        }
        return mps < FadedMps ? (0, 0) : (mps / law.EyewallRatio, moisture);
    }

    private (double X, double Z) Drift(double x, double z, double hours, double sense)
    {
        var (steerX, steerZ) = steering(x, z, hours);
        var north = globe.NorthZ(z);
        var poleward = (globe.Northern(z) ? 1 : -1) * north;
        var west = north;
        var (betaX, betaZ) = (config.BetaDriftMps * Math.Sqrt(0.5) * west, config.BetaDriftMps * Math.Sqrt(0.5) * poleward * sense);
        var (driftX, driftZ) = (steerX + betaX, steerZ + betaZ);
        var speed = Math.Sqrt(driftX * driftX + driftZ * driftZ);
        return speed > config.FastestMps ? (driftX * config.FastestMps / speed, driftZ * config.FastestMps / speed) : (driftX, driftZ);
    }

}
