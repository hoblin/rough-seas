using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Vintagestory.API.Server;

namespace RoughSeas.SeaAndWeather;

public class SeaModel(SeaWeatherSystem sea, ICoreServerAPI sapi, SeaWeatherModel model, WaterBody water) : ISeaModel, ISeaSource
{
    private const int CacheLimit = 4096;

    private static readonly (double X, double Z)[] RegionSamples = [(0.5, 0.5), (0.25, 0.25), (0.75, 0.25), (0.25, 0.75), (0.75, 0.75)];

    private readonly WindSea windSea = new(sea.Config.Waves);
    private readonly BeaufortScale beaufort = new(sea.Config.Beaufort);
    private readonly ConcurrentDictionary<(int X, int Z), (double Hours, double Mps)> regions = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), WaveGeneration> generations = new(Environment.ProcessorCount, 0);

    public SeaClock Clock => sea.Clock;

    public SeaWeatherModel Weather => model;

    private double Now => Clock.Hours;

    public static IEnumerable<(double X, double Z)> SamplesOf(int regionX, int regionZ, int regionSize) =>
        RegionSamples.Select(sample => ((regionX + sample.X) * regionSize, (regionZ + sample.Z) * regionSize));

    public SeaState At(double x, double z) => At(x, z, Now);

    public SeaState At(double x, double z, double totalHours)
    {
        var wind = model.Wind(x, z, totalHours);
        var (height, period) = Waves(x, z, totalHours, wind);
        return new SeaState(wind.X, wind.Z, beaufort.ForceAt(wind.Speed).Force, height, period, wind.Presence, wind.StormCode);
    }

    public SeaSample Sample(double x, double z)
    {
        var hours = Now;
        var wind = model.Wind(x, z, hours);
        var (height, period) = Waves(x, z, hours, wind);
        var current = model.Current(x, z, hours);
        var everyday = EverydayWavesAt(x, z);
        return new SeaSample(wind.X, wind.Z, wind.Presence, model.RainCloudness(x, z, hours), height, period, current.X, current.Z, current.WaterCelsius, water.DepthHere(x, z),
            model.AirWarmth(x, z, hours), Array.FindIndex(sea.Config.Lows.Names, name => name.Code == wind.StormCode) + 1, everyday.Height, everyday.Period);
    }

    public SeaCurrent CurrentAt(double x, double z) => model.Current(x, z, Now);

    public (double Height, double Period) WavesAt(double x, double z) => Waves(x, z, Now, model.Wind(x, z, Now));

    public (double Height, double Period) EverydayWavesIn(double cellX, double cellZ, int cellBlocks) =>
        SeaMapServer.CellSamples
            .Select(at => EverydayWavesAt(cellX + at.X * cellBlocks, cellZ + at.Z * cellBlocks))
            .FirstOrDefault(waves => waves.Height > 0);

    public (double Height, double Period) EverydayWavesAt(double x, double z)
    {
        var (windX, windZ) = model.EverydayWind(x, z, Now);
        var speed = Math.Sqrt(windX * windX + windZ * windZ);
        if (speed <= 0) return (0, 0);
        var reach = water.Upwind(x, z, Compass.Radians(windX, windZ));
        return reach.FetchMetres > 0 ? windSea.Grow(speed, reach.FetchMetres, reach.MeanDepthMetres) : (0, 0);
    }

    public IEnumerable<Low> StormsWithin(double x, double z, double range) =>
        model.Lows.Alive(x, z, Now, range).Where(low => low.IsLow && model.Lows.Name(low, low.StateAt(Now)) != null);

    public bool IsSea(double x, double z) => model.IsSea(x, z);

    public WindSample StormsAt(double x, double z, double totalHours) => model.StormsAt(x, z, totalHours);

    public (double X, double Z) Wind(double x, double z)
    {
        var wind = model.Wind(x, z, Now);
        return (wind.X, wind.Z);
    }

    public double StormPresence(double x, double z) => model.StormsAt(x, z, Now).Presence;

    public Reach Upwind(double x, double z, double towardRadians) => water.Upwind(x, z, towardRadians);

    public void Forget()
    {
        model.Forget();
        water.Forget();
        regions.Clear();
        generations.Clear();
    }

    public WaveGeneration Generation(double x, double z, long slot)
    {
        var regionSize = sapi.WorldManager.RegionSize;
        return GenerationOf((int)Math.Floor(x / regionSize), (int)Math.Floor(z / regionSize), slot);
    }

    /// <summary>The waves a slot of <c>seaSampleHours</c> raises over a region: the highest sea of the region and its eight neighbours as the slot began.</summary>
    public WaveGeneration GenerationOf(int regionX, int regionZ, long slot, IEnumerable<(double X, double Z)>? water = null)
    {
        if (generations.TryGetValue((regionX, regionZ, slot), out var cached)) return cached;
        if (generations.Count > CacheLimit) generations.Clear();
        var started = Stopwatch.StartNew();
        var hours = slot * sea.Config.SeaSampleHours;
        var regionSize = sapi.WorldManager.RegionSize;
        var highest = Enumerable.Range(-1, 3)
            .SelectMany(dx => Enumerable.Range(-1, 3).SelectMany(dz => SamplesOf(regionX + dx, regionZ + dz, regionSize)))
            .Concat(water ?? [])
            .Select(at => At(at.X, at.Z, hours))
            .MaxBy(state => state.WaveHeight);
        var generation = highest.WaveHeight > 0 ? new WaveGeneration(Math.Atan2(highest.WindZ, highest.WindX), highest.WavePeriod) : default;
        sea.Log("waves of region {0} {1} at slot {2}: toward {3:F0}°, every {4:F1} s, under {5:F1} m; {6} ms",
            regionX, regionZ, slot, (generation.TowardRadians * 180 / Math.PI + 360) % 360, generation.Period, highest.WaveHeight, started.ElapsedMilliseconds);
        return generations[(regionX, regionZ, slot)] = generation;
    }

    public string WaterHere(double x, double z) => water.Describe(x, z);

    public float? RainCloudness(double x, double z, double totalDays)
    {
        using var _ = sea.Budget.Measure();
        var hours = totalDays * sapi.World.Calendar.HoursPerDay;
        return Math.Abs(hours - Now) <= sea.Config.Air.InPlayDays * sapi.World.Calendar.HoursPerDay
            ? (float)model.RainCloudness(x, z, hours)
            : (float)model.ShowerCloudness(x, z, hours);
    }

    /// <summary>
    /// A region's wind for vanilla's region state: the strongest of five samples, so that readers of the region alone
    /// (wind sound, windmills, clouds) feel a squall anywhere in it.
    /// </summary>
    public double RegionMps(int regionX, int regionZ)
    {
        var now = Now;
        if (regions.TryGetValue((regionX, regionZ), out var cached) && Math.Abs(now - cached.Hours) < sea.Config.Vanilla.RegionRefreshHours) return cached.Mps;
        if (regions.Count > CacheLimit) regions.Clear();
        var mps = SamplesOf(regionX, regionZ, sapi.WorldManager.RegionSize).Max(at => model.Wind(at.X, at.Z, now).Speed);
        regions[(regionX, regionZ)] = (now, mps);
        return mps;
    }

    private (double Height, double Period) Waves(double x, double z, double hours, WindSample wind)
    {
        if (wind.Speed <= 0) return (0, 0);
        var reach = water.Upwind(x, z, Compass.Radians(wind.X, wind.Z));
        if (reach.FetchMetres <= 0) return (0, 0);
        return model.SustainedWinds(x, z, hours, wind.Speed)
            .Select(sustained => windSea.Grow(sustained.Mps, reach.FetchMetres, reach.MeanDepthMetres, sustained.Hours))
            .MaxBy(sea => sea.Height);
    }
}
