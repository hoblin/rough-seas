using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

/// <summary>What the storms round a place do there.</summary>
/// <param name="Flashes">Ground strikes a square kilometre an hour.</param>
/// <param name="CoolingKelvin">How much colder their outflow has made the air.</param>
public readonly record struct ConvectionHere(double RainMmPerHour, double GustX, double GustZ, double Flashes, double CoolingKelvin);

/// <summary>
/// The world's showers, thunderstorms and squalls: seeds drawn in every square each slot, as many as the weather
/// rebuilds for, each at a place and a moment the world's seed draws, which grows into a chain of cells where the food
/// there sets it off and fades where it doesn't. The same seed gives the same chain whoever asks; chains are worked out
/// only where something asks for them, near players. Storms that run into each other become one, and each is kept once:
/// whoever asks for a storm gets that one.
/// </summary>
public class ConvectiveCells(ConvectionConfig config, long seed, Globe globe, CellLife life)
{
    private const int TileBlocks = 512;
    private const int CacheLimit = 20000;
    private const int BornLimit = 400000;
    private const double SecondsPerHour = 3600;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Lazy<CellChain[]>> born = new(Environment.ProcessorCount, 0);
    private readonly HashSet<Storm> storms = [];
    private readonly HashSet<(int X, int Z, long Slot, int Index)> grown = [];
    private readonly ConcurrentDictionary<(int X, int Z, long Hour), (int Merges, StormsNear Storms)> nearTile = new(Environment.ProcessorCount, 0);
    private int merges;
    private int seeded;
    private int seedLimit = BornLimit;
    private long newestSlot = long.MinValue;
    private readonly object forgetting = new();

    public ConvectionHere At(double x, double z, double hours) => Near(x, z, hours).At(x, z, hours, globe.BlockMetres);

    /// <summary>Every storm whose rain, gust front or chill may reach into a rectangle of blocks at some time between two hours.</summary>
    public Storm[] Reaching(double westX, double northZ, double eastX, double southZ, double fromHours, double toHours)
    {
        var (middleX, middleZ) = ((westX + eastX) / 2, (northZ + southZ) / 2);
        var half = Math.Sqrt((eastX - westX) * (eastX - westX) + (southZ - northZ) * (southZ - northZ)) / 2;
        bool Crosses((double X, double Z) at, double reachMetres, double blocksAnHour, double start, double end)
        {
            if (end < fromHours || start > toHours) return false;
            var reach = globe.Blocks(reachMetres) + (Math.Min(toHours, end) - Math.Max(fromHours, start)) * blocksAnHour;
            var outsideX = Math.Max(0, Math.Max(westX - at.X, at.X - eastX));
            var outsideZ = Math.Max(0, Math.Max(northZ - at.Z, at.Z - southZ));
            return outsideX * outsideX + outsideZ * outsideZ <= reach * reach;
        }
        static double Speed(double x, double z) => Math.Sqrt(x * x + z * z);
        return Around(middleX, middleZ, fromHours, toHours, half).Where(storm =>
            storm.Downpours.Any(cell => Crosses(cell.At(Math.Max(fromHours, cell.StartHours)), cell.ReachMetres, Speed(cell.VelocityX, cell.VelocityZ), cell.StartHours, cell.EndHours))
            || storm.Light is { } light && Crosses(light.At(Math.Max(fromHours, light.StartHours)), light.WidestRadiusMetres, Speed(light.VelocityX, light.VelocityZ), light.StartHours, light.EndHours))
            .ToArray();
    }

    /// <summary>The storms alive within a range of a place at an hour, nearest first.</summary>
    public IEnumerable<Storm> Alive(double x, double z, double hours, double range) =>
        Around(x, z, hours, hours, range).Select(storm => (Storm: storm, Away: Away(storm, x, z, hours))).Where(found => found.Away <= range).OrderBy(found => found.Away).Select(found => found.Storm);

    public ConvectiveKind Kind(Storm storm) => storm.Kind(config);

    public void Forget()
    {
        born.Clear();
        seeded = 0;
        seedLimit = BornLimit;
        nearTile.Clear();
        lock (storms)
        {
            storms.Clear();
            grown.Clear();
        }
    }

    /// <summary>How far the nearest of a storm's living downpours, or its light rain, stands from a place.</summary>
    private static double Away(Storm storm, double x, double z, double hours)
    {
        double Distance((double X, double Z) at) => Math.Sqrt((at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z));
        var light = storm.Light is { } falling && falling.Falls(hours) ? Distance(falling.At(hours)) : double.PositiveInfinity;
        return storm.Downpours.Where(cell => cell.IsAlive(hours)).Select(cell => Distance(cell.At(hours))).Append(light).Min();
    }

    /// <summary>The storms known once those that may reach a place are grown, each with all it has run into.</summary>
    private Storm[] Around(double x, double z, double fromHours, double toHours, double range)
    {
        var chains = Candidates(x, z, fromHours, toHours, range).ToArray();
        lock (storms)
        {
            foreach (var chain in chains)
            {
                if (!grown.Add(chain.Key)) continue;
                var storm = Storm.From(chain, config.Merging, globe.BlockMetres).Gather(storms);
                storms.Add(storm);
                if (storm.Seeds.Length > 1) merges++;
            }
            return storms.Where(storm => storm.DiesHours > fromHours && storm.BornHours <= toHours).ToArray();
        }
    }

    private StormsNear Near(double x, double z, double hours)
    {
        var key = ((int)Math.Floor(x / TileBlocks), (int)Math.Floor(z / TileBlocks), (long)Math.Floor(hours));
        if (nearTile.TryGetValue(key, out var kept) && kept.Merges == Volatile.Read(ref merges)) return kept.Storms;
        if (nearTile.Count > CacheLimit) nearTile.Clear();
        var (tileX, tileZ, hour) = key;
        var near = StormsNear.Of(Reaching(tileX * TileBlocks, tileZ * TileBlocks, (tileX + 1) * TileBlocks, (tileZ + 1) * TileBlocks, hour, hour + 1));
        nearTile[key] = (Volatile.Read(ref merges), near);
        return near;
    }

    private IEnumerable<CellChain> Candidates(double x, double z, double fromHours, double toHours, double range)
    {
        var square = globe.Blocks(config.SeedKm * 1000);
        var firstSlot = (long)Math.Floor((fromHours - config.LongestLifeHours) / config.SlotHours);
        var lastSlot = (long)Math.Floor(toHours / config.SlotHours);
        if (Volatile.Read(ref seeded) > Volatile.Read(ref seedLimit)) ForgetOldSeeds();
        if (lastSlot > Interlocked.Read(ref newestSlot)) Interlocked.Exchange(ref newestSlot, lastSlot);
        var back = life.Trace(x, z, toHours, firstSlot * config.SlotHours);
        var (hereX, hereZ) = life.SteeringBlocks(x, z, toHours);
        var window = Math.Sqrt(hereX * hereX + hereZ * hereZ) * (toHours - fromHours);
        for (var slot = firstSlot; slot <= lastSlot; slot++)
        {
            var bornHours = (slot + 0.5) * config.SlotHours;
            var age = Math.Clamp(toHours - slot * config.SlotHours, 0, config.LongestLifeHours + config.SlotHours);
            var (fromX, fromZ) = back.At(bornHours);
            var band = globe.Blocks(life.BandMetres(age) + life.WidestReachMetres) + range + window;
            var (centreX, centreZ, half) = (fromX, fromZ, band + Drift(fromX, fromZ, bornHours, band, age));
            for (var squareX = (int)Math.Floor((centreX - half) / square); squareX <= (int)Math.Floor((centreX + half) / square); squareX++)
            for (var squareZ = (int)Math.Floor((centreZ - half) / square); squareZ <= (int)Math.Floor((centreZ + half) / square); squareZ++)
            {
                var chains = born.GetOrAdd((squareX, squareZ, slot), static (key, field) =>
                {
                    Interlocked.Increment(ref field.seeded);
                    return new Lazy<CellChain[]>(() => field.Brew(key.X, key.Z, key.Slot));
                }, this).Value;
                foreach (var chain in chains) yield return chain;
            }
        }
    }

    /// <summary>
    /// How far apart paths that start within a band of each other may run over an age: the steering wind's difference
    /// across the band, and half a slot's worth of the wind's own travel, for a seed born at any moment of its slot.
    /// </summary>
    private double Drift(double x, double z, double hours, double band, double ageHours)
    {
        var (windX, windZ) = life.SteeringBlocks(x, z, hours);
        var spread = 0.0;
        foreach (var (dx, dz) in Sides)
        {
            var (sideX, sideZ) = life.SteeringBlocks(x + dx * band, z + dz * band, hours);
            spread = Math.Max(spread, Math.Sqrt((sideX - windX) * (sideX - windX) + (sideZ - windZ) * (sideZ - windZ)));
        }
        return spread * ageHours + Math.Sqrt(windX * windX + windZ * windZ) * config.SlotHours / 2;
    }

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>
    /// Forgets the seeds of slots no reader asks for any more: older than a chain's life before the newest slot asked
    /// for, and a chain's life again, for the waves that read the wind that far back. Where the players still ask for
    /// more than the limit, the limit grows to hold them rather than being scanned again at every query.
    /// </summary>
    private void ForgetOldSeeds()
    {
        if (!Monitor.TryEnter(forgetting)) return;
        try
        {
            var kept = Interlocked.Read(ref newestSlot) - (long)Math.Ceiling(2 * config.LongestLifeHours / config.SlotHours) - 1;
            foreach (var key in born.Keys)
            {
                if (key.Slot < kept) born.TryRemove(key, out _);
            }
            lock (storms)
            {
                foreach (var old in storms.Where(storm => storm.DiesHours < kept * config.SlotHours).ToArray())
                {
                    storms.Remove(old);
                    grown.ExceptWith(old.Seeds);
                }
            }
            var count = born.Count;
            Volatile.Write(ref seeded, count);
            Volatile.Write(ref seedLimit, Math.Max(BornLimit, 2 * count));
        }
        finally
        {
            Monitor.Exit(forgetting);
        }
    }

    /// <summary>The chains a square grows in a slot, each at its own place and moment, as many as the most the weather rebuilds for anywhere its draws fall.</summary>
    private CellChain[] Brew(int squareX, int squareZ, long slot)
    {
        var rand = new LCGRandom(seed + 15485863);
        rand.InitPositionSeed(squareX, (int)slot, squareZ);
        var square = globe.Blocks(config.SeedKm * 1000);
        var chains = new List<CellChain>();
        var most = 1.0;
        for (var index = 0; index < most; index++)
        {
            var x = (squareX + rand.NextDouble()) * square;
            var z = (squareZ + rand.NextDouble()) * square;
            var bornHours = (slot + rand.NextDouble()) * config.SlotHours;
            var calm = rand.NextDouble() * GameMath.TWOPI;
            var (renewal, kept) = (index + rand.NextDouble(), rand.NextDouble());
            var (chain, hosts) = life.Live((squareX, squareZ, slot, index), x, z, bornHours, calm, renewal, kept);
            most = Math.Max(most, hosts);
            if (chain != null) chains.Add(chain);
        }
        return [.. chains];
    }
}
