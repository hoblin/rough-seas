using Vintagestory.API.Util;
using Vintagestory.API.Common;
using System;
using System.Collections.Concurrent;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The sea map as a client holds it: the snapshots the server sends, each region's grid of the large weather eased from
/// its last snapshot to its newest over the map's update interval, and the showers and thunderstorms reaching it, whose
/// rain, gusts, chill and strikes it works out at any point and time from their cells, as the server's model does. A client reads the sea through it (<see cref="SeaMapClient"/>), and the server
/// keeps a copy of what it sent (<see cref="SeaMapServer.Sent"/>), so it reads the same numbers its clients draw from,
/// save for a region a client takes for the first time: the client reads that snapshot at once, while the copy still
/// eases from the one before.
/// </summary>
public class SeaMap(SeaWeatherConfig config, SeaClock clock, Func<int> regionSize, Func<double> unpausedSeconds, Func<double> blockMetres, Func<double>? hoursPerDay = null)
    : ISeaSource
{
    private readonly ConcurrentDictionary<(int X, int Z), Region> regions = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z), (SeaSample[] Nodes, int Side, double ReceivedSeconds)> farSky = new(Environment.ProcessorCount, 0);
    private readonly BeaufortScale beaufort = new(config.Beaufort);

    public SeaSample Sample(double x, double z) =>
        Fresh(RegionOf(x, z)) is { } region ? Large(x, z).With(region.Storms.At(x, z, Now, blockMetres())) : Large(x, z);

    /// <summary>The clouds of the showers and thunderstorms over a place, or as many blocks round it as a margin.</summary>
    public StormCloud StormCloudAt(double x, double z, double marginBlocks = 0) =>
        Fresh(RegionOf(x, z)) is { } region ? region.Storms.CloudAt(x, z, Now, blockMetres(), marginBlocks * blockMetres()) : default;

    /// <summary>The game hour the map shows.</summary>
    public double Hours => Now;

    /// <summary>How many metres of the weather a block stands for.</summary>
    public double BlockMetres => blockMetres();

    /// <summary>The large weather's wind and cloud there, the steady wind clouds drift with: from the snapshots, and beyond them from the far sky.</summary>
    public SeaSample SkySample(double x, double z) => Covers(x, z) ? Large(x, z) : FarSky(x, z);

    public (double X, double Z) LargeWind(double x, double z)
    {
        var sample = Large(x, z);
        return (sample.WindX, sample.WindZ);
    }

    /// <summary>The large weather there, blended between the grid's points.</summary>
    private SeaSample Large(double x, double z)
    {
        var cellBlocks = config.Map.CellBlocks;
        var cellX = x / cellBlocks - 0.5;
        var cellZ = z / cellBlocks - 0.5;
        var leftX = (int)Math.Floor(cellX);
        var topZ = (int)Math.Floor(cellZ);
        var (tx, tz) = (cellX - leftX, cellZ - topZ);

        Span<double> sum = stackalloc double[15];
        var (weight, heaviest, rank) = (0.0, 0.0, 0.0);
        Span<(double, CloudCover)> corners = stackalloc (double, CloudCover)[4];
        var found = 0;
        for (var dx = 0; dx <= 1; dx++)
        for (var dz = 0; dz <= 1; dz++)
        {
            if (Cell(leftX + dx, topZ + dz) is not { } cell) continue;
            var w = (dx == 0 ? 1 - tx : tx) * (dz == 0 ? 1 - tz : tz);
            Accumulate(sum, cell, w);
            corners[found++] = (w, cell.Clouds);
            weight += w;
            if (w <= heaviest) continue;
            (heaviest, rank) = (w, cell.StormRank);
        }
        if (weight <= 0) return default;
        return new SeaSample(sum[0] / weight, sum[1] / weight, sum[2] / weight, sum[3] / weight, sum[4] / weight, sum[5] / weight, sum[6] / weight, sum[7] / weight,
            sum[8] / weight, sum[9] / weight, sum[10] / weight, rank, sum[12] / weight, sum[13] / weight, CloudCover.Blended(corners[..found]), sum[14] / weight);
    }

    public (double X, double Z) Wind(double x, double z)
    {
        var sample = Sample(x, z);
        return (sample.WindX, sample.WindZ);
    }

    public double StormPresence(double x, double z) => Sample(x, z).StormPresence;

    public SeaState At(double x, double z)
    {
        var sample = Sample(x, z);
        return new SeaState(sample.WindX, sample.WindZ, beaufort.ForceAt(sample.WindSpeed).Force, sample.WaveHeight, sample.WavePeriod,
            sample.StormPresence, config.Lows.CodeOf(sample.StormRank));
    }

    public SeaCurrent CurrentAt(double x, double z)
    {
        var sample = Sample(x, z);
        return new SeaCurrent(sample.CurrentX, sample.CurrentZ, sample.WaterCelsius, null);
    }

    public float? RainCloudness(double x, double z, double totalDays) =>
        Covers(x, z) && Near(totalDays) ? (float)config.Air.Cloudness(Sample(x, z).RainMmPerHour) : null;

    public double? AirWarmth(double x, double z, double totalDays) => Covers(x, z) && Near(totalDays) ? Sample(x, z).AirWarmth : null;

    // A known limitation, see docs/sea-and-weather.md, "The weather".
    private bool Near(double totalDays) => Math.Abs(totalDays * HoursPerDay - Now) <= config.Air.InPlayDays * HoursPerDay;

    public double RegionMps(int regionX, int regionZ) => Fresh((regionX, regionZ))?.Mps ?? 0;

    public WaveGeneration Generation(double x, double z, long slot) => Fresh(RegionOf(x, z))?.Generation(slot) ?? default;

    public bool Covers(double x, double z) => Fresh(RegionOf(x, z)) != null;

    /// <summary>Whether the sky over a place is known: by a snapshot, or by the far sky beyond them.</summary>
    public bool CoversSky(double x, double z) => Covers(x, z) || FarRegion(RegionOf(x, z)) != null;

    /// <summary>Takes the far sky of a region no snapshot reaches.</summary>
    public void Receive(SkyField field)
    {
        if (field.Version != SkyField.CurrentVersion) return;
        farSky[(field.RegionX, field.RegionZ)] = (field.Samples(), field.NodesPerSide, unpausedSeconds());
        foreach (var stale in farSky.Keys) FarRegion(stale);
    }

    /// <summary>The far sky's wind and cloud, blended between its nodes, where no snapshot reaches.</summary>
    private SeaSample FarSky(double x, double z)
    {
        if (FarRegion(RegionOf(x, z)) is not { } here) return default;
        var nodeBlocks = (double)regionSize() / here.Side;
        var (nodeX, nodeZ) = (x / nodeBlocks - 0.5, z / nodeBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(nodeX), (int)Math.Floor(nodeZ));
        var (tx, tz) = (nodeX - westX, nodeZ - northZ);
        var (weight, windX, windZ, found) = (0.0, 0.0, 0.0, 0);
        Span<(double, CloudCover)> corners = stackalloc (double, CloudCover)[4];
        for (var dx = 0; dx <= 1; dx++)
        for (var dz = 0; dz <= 1; dz++)
        {
            var (atX, atZ) = (westX + dx, northZ + dz);
            var region = ((int)Math.Floor((double)atX / here.Side), (int)Math.Floor((double)atZ / here.Side));
            if (FarRegion(region) is not { } node || node.Side != here.Side) continue;
            var sample = node.Nodes[(atZ - region.Item2 * here.Side) * here.Side + atX - region.Item1 * here.Side];
            var w = (dx == 0 ? 1 - tx : tx) * (dz == 0 ? 1 - tz : tz);
            (weight, windX, windZ) = (weight + w, windX + w * sample.WindX, windZ + w * sample.WindZ);
            corners[found++] = (w, sample.Clouds);
        }
        return weight <= 0 ? default : new SeaSample(windX / weight, windZ / weight, 0, 0, 0, 0, 0, 0, 0, Clouds: CloudCover.Blended(corners[..found]));
    }

    private (SeaSample[] Nodes, int Side, double ReceivedSeconds)? FarRegion((int X, int Z) key)
    {
        if (!farSky.TryGetValue(key, out var held)) return null;
        if (unpausedSeconds() - held.ReceivedSeconds <= config.Sky.FarSkySeconds * FarSkyMissed) return held;
        farSky.TryRemove(key, out _);
        return null;
    }

    /// <summary>How many sendings of the far sky may be missed before what is held of it goes stale.</summary>
    private const double FarSkyMissed = 3;

    public bool CoversRegion(int regionX, int regionZ) => Fresh((regionX, regionZ)) != null;

    public void Receive(SeaMapSnapshot snapshot)
    {
        if (snapshot.Version != SeaMapSnapshot.CurrentVersion) return;
        var key = (snapshot.RegionX, snapshot.RegionZ);
        var samples = snapshot.Samples();
        var generations = snapshot.Generations();
        var storms = snapshot.Storms();
        var received = unpausedSeconds();
        regions.AddOrUpdate(key,
            _ => new Region(samples, samples, snapshot.TotalHours, received, 0, snapshot.CellsPerSide, snapshot.RegionMps, snapshot.FirstWaveSlot, generations, storms),
            (_, old) => snapshot.TotalHours < old.SnapshotHours
                ? old
                : new Region(old.Side == snapshot.CellsPerSide ? old.To : samples, samples, snapshot.TotalHours, received,
                    Span(received - old.ReceivedSeconds), snapshot.CellsPerSide, snapshot.RegionMps, snapshot.FirstWaveSlot, generations, storms));
        foreach (var stale in regions.Keys) Fresh(stale);
    }

    /// <summary>A snapshot stored with a map region, taken only while no older in game time than a live one stays fresh.</summary>
    public void Restore(SeaMapSnapshot snapshot)
    {
        if (clock.Hours - snapshot.TotalHours <= clock.HoursAt(config.Map.StaleSeconds)) Receive(snapshot);
    }

    /// <summary>Takes back the snapshot a loaded map region stores, as <see cref="Restore(SeaMapSnapshot)"/> does.</summary>
    public void Restore(IMapRegion region, SeaWeatherSystem sea)
    {
        if (region.GetModdata(SeaMapSnapshot.ModdataKey) is not { } data) return;
        try
        {
            Restore(SerializerUtil.Deserialize<SeaMapSnapshot>(data));
        }
        catch (Exception exception)
        {
            sea.Log("unreadable sea map in a map region: {0}", exception.Message);
        }
    }

    public void Forget(int regionX, int regionZ) => regions.TryRemove((regionX, regionZ), out _);

    private const double DefaultHoursPerDay = 24;

    private double HoursPerDay => hoursPerDay?.Invoke() ?? DefaultHoursPerDay;

    private double Now => clock.Hours;

    private double Span(double seconds) => seconds <= config.Map.StaleSeconds ? clock.HoursAt(config.Map.UpdateSeconds) : 0;

    private (int X, int Z) RegionOf(double x, double z) => ((int)Math.Floor(x / regionSize()), (int)Math.Floor(z / regionSize()));

    private Region? Fresh((int X, int Z) key)
    {
        if (!regions.TryGetValue(key, out var region)) return null;
        if (unpausedSeconds() - region.ReceivedSeconds <= config.Map.StaleSeconds) return region;
        regions.TryRemove(key, out _);
        return null;
    }

    private SeaSample? Cell(int cellX, int cellZ)
    {
        var side = regionSize() / config.Map.CellBlocks;
        var regionX = (int)Math.Floor((double)cellX / side);
        var regionZ = (int)Math.Floor((double)cellZ / side);
        if (Fresh((regionX, regionZ)) is not { } region || region.Side != side) return null;
        return region.At(cellX - regionX * side, cellZ - regionZ * side, Now);
    }

    private static void Accumulate(Span<double> sum, SeaSample cell, double w)
    {
        sum[0] += cell.WindX * w;
        sum[1] += cell.WindZ * w;
        sum[2] += cell.StormPresence * w;
        sum[3] += cell.RainMmPerHour * w;
        sum[4] += cell.WaveHeight * w;
        sum[5] += cell.WavePeriod * w;
        sum[6] += cell.CurrentX * w;
        sum[7] += cell.CurrentZ * w;
        sum[8] += cell.WaterCelsius * w;
        sum[9] += cell.Depth * w;
        sum[10] += cell.AirWarmth * w;
        sum[12] += cell.EverydayWaveHeight * w;
        sum[13] += cell.EverydayWavePeriod * w;
        sum[14] += cell.Humidity * w;
    }

    private sealed record Region(SeaSample[] From, SeaSample[] To, double SnapshotHours, double ReceivedSeconds, double SpanHours, int Side, double Mps,
        long FirstWaveSlot, WaveGeneration[] Generations, StormsNear Storms)
    {
        public SeaSample At(int cellX, int cellZ, double now)
        {
            var index = cellZ * Side + cellX;
            var t = SpanHours > 0 ? GameMath.Clamp((now - SnapshotHours) / SpanHours, 0, 1) : 1;
            return Lerp(From[index], To[index], t);
        }

        public WaveGeneration Generation(long slot) =>
            slot >= FirstWaveSlot && slot - FirstWaveSlot < Generations.Length ? Generations[slot - FirstWaveSlot] : default;

        private static SeaSample Lerp(SeaSample a, SeaSample b, double t) => new(
            a.WindX + (b.WindX - a.WindX) * t,
            a.WindZ + (b.WindZ - a.WindZ) * t,
            a.StormPresence + (b.StormPresence - a.StormPresence) * t,
            a.RainMmPerHour + (b.RainMmPerHour - a.RainMmPerHour) * t,
            a.WaveHeight + (b.WaveHeight - a.WaveHeight) * t,
            a.WavePeriod + (b.WavePeriod - a.WavePeriod) * t,
            a.CurrentX + (b.CurrentX - a.CurrentX) * t,
            a.CurrentZ + (b.CurrentZ - a.CurrentZ) * t,
            a.WaterCelsius + (b.WaterCelsius - a.WaterCelsius) * t,
            a.Depth + (b.Depth - a.Depth) * t,
            a.AirWarmth + (b.AirWarmth - a.AirWarmth) * t,
            t < 0.5 ? a.StormRank : b.StormRank,
            a.EverydayWaveHeight + (b.EverydayWaveHeight - a.EverydayWaveHeight) * t,
            a.EverydayWavePeriod + (b.EverydayWavePeriod - a.EverydayWavePeriod) * t,
            CloudCover.Blended([(1 - t, a.Clouds), (t, b.Clouds)]),
            a.Humidity + (b.Humidity - a.Humidity) * t);
    }
}
