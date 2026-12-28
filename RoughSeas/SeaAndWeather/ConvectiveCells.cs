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
/// <param name="CoolingKelvin">How much colder the outflow of a cell here has made the air.</param>
public readonly record struct ConvectionHere(double RainMmPerHour, double GustX, double GustZ, double Flashes, double CoolingKelvin)
{
    public static ConvectionHere Of(ConvectiveCell[] cells, double x, double z, double hours, double blockMetres)
    {
        double rain = 0, gustX = 0, gustZ = 0, flashes = 0, cooling = 0;
        for (var i = 0; i < cells.Length; i++)
        {
            var cell = cells[i];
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
/// The world's showers, thunderstorms and squalls: seeds drawn in every square each slot, as many as the weather
/// rebuilds for, each at a place and a moment the world's seed draws, which grows into a chain of cells where the food
/// there sets it off and fades where it doesn't. The same seed gives the same chain whoever asks; chains are worked out
/// only where something asks for them, near players.
/// </summary>
public class ConvectiveCells(ConvectionConfig config, long seed, Globe globe, CellLife life)
{
    private const int TileBlocks = 512;
    private const int CacheLimit = 20000;
    private const int BornLimit = 400000;
    private const double SecondsPerHour = 3600;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), Lazy<CellChain[]>> born = new(Environment.ProcessorCount, 0);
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
        return Candidates(middleX, middleZ, fromHours, toHours, half).SelectMany(chain => chain.Cells).Where(cell =>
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

    /// <summary>The chains alive within a range of a place at an hour, nearest first.</summary>
    public IEnumerable<CellChain> Alive(double x, double z, double hours, double range) =>
        Candidates(x, z, hours, hours, range)
            .Where(chain => chain.Cells.Any(cell => cell.IsAlive(hours) && Distance(cell, x, z, hours) <= range))
            .OrderBy(chain => chain.Cells.Where(cell => cell.IsAlive(hours)).Min(cell => Distance(cell, x, z, hours)));

    public ConvectiveKind Kind(CellChain chain) => chain.Kind(config);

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
