using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Vintagestory.API.Server;

namespace RoughSeas.SeaAndWeather;

public class SeaModel(SeaWeatherSystem sea, ICoreServerAPI sapi, SeaWeatherModel model, WaterBody water) : ISeaModel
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
        var (height, period, _) = Waves(x, z, totalHours);
        return new SeaState(wind.X, wind.Z, beaufort.ForceAt(wind.Speed).Force, height, period, wind.Presence, wind.StormCode);
    }

    /// <summary>The large weather at a place for the sea map's grid: its wind, rain and warmth without the showers and thunderstorms, which the map carries as cells; the waves, raised by both.</summary>
    public SeaSample Sample(double x, double z, double hours)
    {
        var large = model.LargeWind(x, z, hours);
        var (height, period, _) = Waves(x, z, hours);
        var current = model.Current(x, z, hours);
        var everyday = EverydayWavesAt(x, z, hours);
        var air = model.Air.At(x, z, hours);
        return new SeaSample(large.X, large.Z, large.Presence, model.LargeRainMmPerHour(x, z, hours), height, period, current.X, current.Z, current.WaterCelsius,
            water.DepthHere(x, z), air.WarmthCelsius, sea.Config.Lows.RankOf(large.StormCode), everyday.Height, everyday.Period, model.CloudsAt(x, z, hours), air.Humidity + air.Fog);
    }

    public SeaCurrent CurrentAt(double x, double z) => model.Current(x, z, Now);

    public (double Height, double Period) WavesAt(double x, double z, double hours)
    {
        var (height, period, _) = Waves(x, z, hours);
        return (height, period);
    }

    public (double Height, double Period) EverydayWavesIn(double cellX, double cellZ, int cellBlocks, double hours) =>
        SeaMapServer.CellSamples
            .Select(at => EverydayWavesAt(cellX + at.X * cellBlocks, cellZ + at.Z * cellBlocks, hours))
            .FirstOrDefault(waves => waves.Height > 0);

    public (double Height, double Period) EverydayWavesAt(double x, double z, double hours)
    {
        var (windX, windZ) = model.EverydayWind(x, z, hours);
        var speed = Math.Sqrt(windX * windX + windZ * windZ);
        if (speed <= 0) return (0, 0);
        var reach = water.Upwind(x, z, Compass.Radians(windX, windZ));
        return reach.FetchMetres > 0 ? windSea.Grow(speed, reach.FetchMetres, reach.MeanDepthMetres) : (0, 0);
    }

    public IEnumerable<Low> StormsWithin(double x, double z, double range) =>
        model.Lows.Alive(x, z, Now, range).OfType<Low>().Where(low => model.Lows.Name(low, low.StateAt(Now)) != null);

    public bool IsSea(double x, double z) => model.IsSea(x, z);

    public WindSample StormsAt(double x, double z, double totalHours) => model.StormsAt(x, z, totalHours);

    public (double X, double Z) Wind(double x, double z)
    {
        var wind = model.Wind(x, z, Now);
        return (wind.X, wind.Z);
    }

    public Reach Upwind(double x, double z, double towardRadians) => water.Upwind(x, z, towardRadians);

    public void Forget()
    {
        model.Forget();
        water.Forget();
        regions.Clear();
        generations.Clear();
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
            .Select(at => Waves(at.X, at.Z, hours))
            .MaxBy(waves => waves.Height);
        var generation = highest.Height > 0 ? new WaveGeneration(Math.Atan2(highest.Wind.Z, highest.Wind.X), highest.Period) : default;
        sea.Log("waves of region {0} {1} at slot {2}: toward {3:F0}°, every {4:F1} s, under {5:F1} m; {6} ms",
            regionX, regionZ, slot, (generation.TowardRadians * 180 / Math.PI + 360) % 360, generation.Period, highest.Height, started.ElapsedMilliseconds);
        return generations[(regionX, regionZ, slot)] = generation;
    }

    public string WaterHere(double x, double z) => water.Describe(x, z);

    /// <summary>
    /// A region's wind for vanilla's region state: the strongest of five samples of the large weather, so that readers of
    /// the region alone (wind sound, windmills, clouds) feel a low's edge anywhere in it. A shower's gust front, far smaller
    /// than the region, reaches a player through the wind at the player's own point.
    /// </summary>
    public double RegionMps(int regionX, int regionZ, double now)
    {
        if (regions.TryGetValue((regionX, regionZ), out var cached) && Math.Abs(now - cached.Hours) < sea.Config.Vanilla.RegionRefreshHours) return cached.Mps;
        if (regions.Count > CacheLimit) regions.Clear();
        var mps = SamplesOf(regionX, regionZ, sapi.WorldManager.RegionSize).Max(at => model.LargeWind(at.X, at.Z, now).Speed);
        regions[(regionX, regionZ)] = (now, mps);
        return mps;
    }

    /// <summary>The higher of two seas: the one the large weather's wind has raised over days, and the young one the gusts of showers and thunderstorms raise their own way.</summary>
    private (double Height, double Period, WindSample Wind) Waves(double x, double z, double hours)
    {
        var large = Raised(x, z, model.LargeWind(x, z, hours), () => model.SustainedWinds(x, z, hours));
        var young = Raised(x, z, model.Wind(x, z, hours), () => model.GustyWinds(x, z, hours));
        return young.Height > large.Height ? young : large;
    }

    private (double Height, double Period, WindSample Wind) Raised(double x, double z, WindSample wind, Func<(double Hours, double Mps)[]> means)
    {
        if (wind.Speed <= 0) return default;
        var reach = water.Upwind(x, z, Compass.Radians(wind.X, wind.Z));
        if (reach.FetchMetres <= 0) return (0, 0, wind);
        var (height, period) = means().Select(mean => windSea.Grow(mean.Mps, reach.FetchMetres, reach.MeanDepthMetres, mean.Hours)).MaxBy(sea => sea.Height);
        return (height, period, wind);
    }
}
