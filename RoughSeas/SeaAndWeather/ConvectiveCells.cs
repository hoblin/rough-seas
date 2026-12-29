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
/// rebuilds for, each at a place and a moment the world's seed draws, which grows into a cell where the food there
/// sets it off and fades where it doesn't. The same seed gives the same cell whoever asks; cells are worked out only
/// where something asks for them, near players. Storms that run into each other become one, and each is kept once:
/// whoever asks for a storm gets that one.
/// </summary>
public class ConvectiveCells(ConvectionConfig config, long seed, Globe globe, CellLife life)
{
    private const int TileBlocks = 512;
    private const int CacheLimit = 20000;
    private const int BornLimit = 400000;
    private const double SecondsPerHour = 3600;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Lazy<(StormSeed Seed, ConvectiveCell Cell)[]>> born = new(Environment.ProcessorCount, 0);
    private readonly HashSet<Storm> storms = [];
    private readonly HashSet<StormSeed> grown = [];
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
        var cells = Candidates(x, z, fromHours, toHours, range).ToArray();
        lock (storms)
        {
            foreach (var (seed, cell) in cells)
            {
                if (!grown.Add(seed)) continue;
                var storm = Storm.From(seed, cell, config.Merging, globe.BlockMetres).Gather(storms);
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

    /// <summary>
    /// The seeds whose cells may reach a place, or a range of it, between two hours. A cell moves straight on the wind it was
    /// born in, so the ones born in a slot come from the stretch of sky that wind crosses over their age.
    /// </summary>
    private IEnumerable<(StormSeed Seed, ConvectiveCell Cell)> Candidates(double x, double z, double fromHours, double toHours, double range)
    {
        var square = globe.Blocks(config.SeedKm * 1000);
        var firstSlot = (long)Math.Floor((fromHours - config.LongestLifeHours) / config.SlotHours);
        var lastSlot = (long)Math.Floor(toHours / config.SlotHours);
        if (Volatile.Read(ref seeded) > Volatile.Read(ref seedLimit)) ForgetOldSeeds();
        if (lastSlot > Interlocked.Read(ref newestSlot)) Interlocked.Exchange(ref newestSlot, lastSlot);
        for (var slot = firstSlot; slot <= lastSlot; slot++)
        {
            var bornHours = (slot + 0.5) * config.SlotHours;
            var youngest = Math.Max(0, fromHours - (slot + 1) * config.SlotHours);
            var oldest = Math.Clamp(toHours - slot * config.SlotHours, youngest, config.LongestLifeHours);
            var wind = life.SteeringBlocks(x, z, bornHours);
            var age = (youngest + oldest) / 2;
            var (centreX, centreZ) = (x - wind.X * age, z - wind.Z * age);
            var reach = range + globe.Blocks(life.WidestReachMetres);
            var (halfX, halfZ) = (reach + Math.Abs(wind.X) * (oldest - youngest) / 2, reach + Math.Abs(wind.Z) * (oldest - youngest) / 2);
            var drift = Unlike(wind, centreX, centreZ, halfX, halfZ, bornHours) * oldest;
            (halfX, halfZ) = (halfX + drift, halfZ + drift);
            for (var squareX = (int)Math.Floor((centreX - halfX) / square); squareX <= (int)Math.Floor((centreX + halfX) / square); squareX++)
            for (var squareZ = (int)Math.Floor((centreZ - halfZ) / square); squareZ <= (int)Math.Floor((centreZ + halfZ) / square); squareZ++)
            {
                var cells = born.GetOrAdd((squareX, squareZ, slot), static (key, field) =>
                {
                    Interlocked.Increment(ref field.seeded);
                    return new Lazy<(StormSeed, ConvectiveCell)[]>(() => field.Brew(key.X, key.Z, key.Slot));
                }, this).Value;
                foreach (var cell in cells) yield return cell;
            }
        }
    }

    /// <summary>How much the wind at the sides of a stretch of sky differs from a wind, blocks an hour.</summary>
    private double Unlike((double X, double Z) wind, double x, double z, double halfX, double halfZ, double hours) =>
        Sides.Max(side =>
        {
            var (sideX, sideZ) = life.SteeringBlocks(x + side.X * halfX, z + side.Z * halfZ, hours);
            return Math.Sqrt((sideX - wind.X) * (sideX - wind.X) + (sideZ - wind.Z) * (sideZ - wind.Z));
        });

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>
    /// Forgets the seeds of slots no reader asks for any more: older than a cell's life before the newest slot asked
    /// for, and a cell's life again, for the waves that read the wind that far back. Where the players still ask for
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

    /// <summary>The cells a square grows in a slot, each at its own place and moment, as many as the most the weather rebuilds for anywhere its draws fall.</summary>
    private (StormSeed Seed, ConvectiveCell Cell)[] Brew(int squareX, int squareZ, long slot)
    {
        var rand = new LCGRandom(seed + 15485863);
        rand.InitPositionSeed(squareX, (int)slot, squareZ);
        var square = globe.Blocks(config.SeedKm * 1000);
        var grown = new List<(StormSeed, ConvectiveCell)>();
        var most = 1.0;
        for (var index = 0; index < most; index++)
        {
            var x = (squareX + rand.NextDouble()) * square;
            var z = (squareZ + rand.NextDouble()) * square;
            var bornHours = (slot + rand.NextDouble()) * config.SlotHours;
            var (cell, hosts) = life.Live(x, z, bornHours, renewal: index + rand.NextDouble());
            most = Math.Max(most, hosts);
            if (cell != null) grown.Add((new StormSeed(squareX, squareZ, slot, index), cell));
        }
        return [.. grown];
    }
}
