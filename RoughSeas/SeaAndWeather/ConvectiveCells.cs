using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The showers' and thunderstorms' weather at a place: a pure function of the cells round it, the place and the time,
/// so the server's model and every map holding the same cells give the same rain, gusts, chill and strikes.
/// </summary>
/// <param name="Flashes">Ground strikes a square kilometre an hour.</param>
/// <param name="CoolingKelvin">How much colder the outflow of a storm here has made the air.</param>
public readonly record struct ConvectionHere(double RainMmPerHour, double GustX, double GustZ, double Flashes, double CoolingKelvin)
{
    public static ConvectionHere Of(IEnumerable<ConvectiveCell> cells, double x, double z, double hours, double blockMetres)
    {
        double rain = 0, gustX = 0, gustZ = 0, flashes = 0, cooling = 0;
        foreach (var cell in cells)
        {
            if (!cell.IsAlive(hours)) continue;
            var (cellX, cellZ) = cell.At(hours);
            var (east, south) = ((x - cellX) * blockMetres, (z - cellZ) * blockMetres);
            var reach = cell.ReachMetres;
            if (east * east + south * south > reach * reach) continue;
            var metres = Math.Sqrt(east * east + south * south);
            rain += cell.RainMmPerHour(metres, hours);
            flashes += cell.Flashes(metres, hours);
            cooling = Math.Max(cooling, cell.Cooling(metres, hours));
            var (outX, outZ) = cell.Outflow(east, south, hours);
            (gustX, gustZ) = (gustX + outX, gustZ + outZ);
        }
        return new ConvectionHere(rain, gustX, gustZ, flashes, cooling);
    }
}

/// <summary>
/// The world's showers and thunderstorms: a seed in every fuel area each slot, at a place and a moment the world's
/// seed draws, which grows into a storm where the food there sets it off and fades where it doesn't. The same seed
/// gives the same storm whoever asks; storms are worked out only where something asks for them, near players.
/// </summary>
public class ConvectiveCells(ConvectionConfig config, long seed, Globe globe, CellLife life)
{
    private const int TileBlocks = 512;
    private const int CacheLimit = 20000;
    private const int BornLimit = 400000;
    private const double SecondsPerHour = 3600;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Lazy<ConvectiveStorm[]>> born = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Hour), ConvectiveCell[]> nearTile = new(Environment.ProcessorCount, 0);
    private int seeded;
    private int seedLimit = BornLimit;
    private long newestSlot = long.MinValue;
    private readonly object forgetting = new();

    public ConvectionHere At(double x, double z, double hours) =>
        ConvectionHere.Of(Near(x, z, hours), x, z, hours, globe.BlockMetres);

    /// <summary>Every cell whose rain, gust front or chill reaches into a rectangle of blocks at some time between two hours.</summary>
    public ConvectiveCell[] Reaching(double westX, double northZ, double eastX, double southZ, double fromHours, double toHours)
    {
        var (middleX, middleZ) = ((westX + eastX) / 2, (northZ + southZ) / 2);
        var half = Math.Sqrt((eastX - westX) * (eastX - westX) + (southZ - northZ) * (southZ - northZ)) / 2;
        return Candidates(middleX, middleZ, fromHours, toHours, half).Distinct().SelectMany(storm => storm.Cells).Where(cell =>
        {
            if (cell.EndHours < fromHours || cell.StartHours > toHours) return false;
            var from = Math.Max(fromHours, cell.StartHours);
            var (cellX, cellZ) = cell.At(from);
            var travel = (Math.Min(toHours, cell.EndHours) - from) * Math.Sqrt(cell.VelocityX * cell.VelocityX + cell.VelocityZ * cell.VelocityZ);
            var reach = globe.Blocks(cell.ReachMetres) + travel;
            var outsideX = Math.Max(0, Math.Max(westX - cellX, cellX - eastX));
            var outsideZ = Math.Max(0, Math.Max(northZ - cellZ, cellZ - southZ));
            return outsideX * outsideX + outsideZ * outsideZ <= reach * reach;
        }).ToArray();
    }

    /// <summary>The storms alive within a range of a place at an hour, nearest first.</summary>
    public IEnumerable<ConvectiveStorm> Alive(double x, double z, double hours, double range) =>
        Candidates(x, z, hours, hours, range)
            .Where(storm => storm.Cells.Any(cell => cell.IsAlive(hours) && Distance(cell, x, z, hours) <= range))
            .Distinct()
            .OrderBy(storm => storm.Cells.Where(cell => cell.IsAlive(hours)).Min(cell => Distance(cell, x, z, hours)));

    public string Name(ConvectiveStorm storm) => storm.Name(config);

    public void Forget()
    {
        born.Clear();
        seeded = 0;
        seedLimit = BornLimit;
        nearTile.Clear();
    }

    private double Distance(ConvectiveCell cell, double x, double z, double hours)
    {
        var (cellX, cellZ) = cell.At(hours);
        return Math.Sqrt((cellX - x) * (cellX - x) + (cellZ - z) * (cellZ - z));
    }

    private ConvectiveCell[] Near(double x, double z, double hours)
    {
        var key = ((int)Math.Floor(x / TileBlocks), (int)Math.Floor(z / TileBlocks), (long)Math.Floor(hours));
        if (nearTile.TryGetValue(key, out var cells)) return cells;
        if (nearTile.Count > CacheLimit) nearTile.Clear();
        return nearTile.GetOrAdd(key, static (tile, field) =>
            field.Reaching(tile.X * TileBlocks, tile.Z * TileBlocks, (tile.X + 1) * TileBlocks, (tile.Z + 1) * TileBlocks, tile.Hour, tile.Hour + 1), this);
    }

    private IEnumerable<ConvectiveStorm> Candidates(double x, double z, double fromHours, double toHours, double range)
    {
        var cell = globe.Blocks(config.SeedKm * 1000);
        var firstSlot = (long)Math.Floor((fromHours - config.LongestLifeHours) / config.SlotHours);
        var lastSlot = (long)Math.Floor(toHours / config.SlotHours);
        if (Volatile.Read(ref seeded) > Volatile.Read(ref seedLimit)) ForgetOldSeeds();
        if (lastSlot > Interlocked.Read(ref newestSlot)) Interlocked.Exchange(ref newestSlot, lastSlot);
        for (var slot = firstSlot; slot <= lastSlot; slot++)
        {
            var age = Math.Clamp(toHours - slot * config.SlotHours, 0, config.LongestLifeHours + config.SlotHours);
            var travel = globe.Blocks(Reach(age)) + range;
            for (var cellX = (int)Math.Floor((x - travel) / cell); cellX <= (int)Math.Floor((x + travel) / cell); cellX++)
            for (var cellZ = (int)Math.Floor((z - travel) / cell); cellZ <= (int)Math.Floor((z + travel) / cell); cellZ++)
            {
                var storms = born.GetOrAdd((cellX, cellZ, slot), static (key, cells) =>
                {
                    Interlocked.Increment(ref cells.seeded);
                    return new Lazy<ConvectiveStorm[]>(() => cells.Brew(key.X, key.Z, key.Slot));
                }, this).Value;
                foreach (var storm in storms) yield return storm;
            }
        }
    }

    /// <summary>The farthest a storm of an age can stand from its seed (<see cref="CellLife"/> lets go of one that goes further), then the reach of its gust front and rain.</summary>
    private double Reach(double ageHours) => config.FastestMps * ageHours * SecondsPerHour + life.WidestReachMetres;

    /// <summary>
    /// Forgets the seeds of slots no reader asks for any more: older than a storm's life before the newest slot asked
    /// for, and a storm's life again, for the waves that read the wind that far back. Where the players still ask for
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
            var count = born.Count;
            Volatile.Write(ref seeded, count);
            Volatile.Write(ref seedLimit, Math.Max(BornLimit, 2 * count));
        }
        finally
        {
            Monitor.Exit(forgetting);
        }
    }

    /// <summary>The storms a square grows in a slot, each at its own place and moment, for as long as each next one finds the weather rebuilding enough for it.</summary>
    private ConvectiveStorm[] Brew(int cellX, int cellZ, long slot)
    {
        var rand = new LCGRandom(seed + 15485863);
        rand.InitPositionSeed(cellX, (int)slot, cellZ);
        var cell = globe.Blocks(config.SeedKm * 1000);
        var storms = new List<ConvectiveStorm>();
        while (true)
        {
            var x = (cellX + rand.NextDouble()) * cell;
            var z = (cellZ + rand.NextDouble()) * cell;
            var bornHours = (slot + rand.NextDouble()) * config.SlotHours;
            var calm = rand.NextDouble() * GameMath.TWOPI;
            var index = storms.Count;
            if (life.Live((cellX, cellZ, slot, index), x, z, bornHours, calm, index + rand.NextDouble()) is not { } storm) return [.. storms];
            storms.Add(storm);
        }
    }
}
