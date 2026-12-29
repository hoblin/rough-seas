using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

/// <summary>What the storms round a place do there.</summary>
/// <param name="Strikes">Ground strikes a square kilometre an hour.</param>
/// <param name="CoolingKelvin">How much colder their outflow has made the air.</param>
public readonly record struct ConvectionHere(double RainMmPerHour, double GustX, double GustZ, double Strikes, double CoolingKelvin);

/// <summary>
/// The world's showers, thunderstorms and squalls. The sky is laid out in patches as wide as a storm grows, each for a few
/// hours: in every square of a patch the world's seed draws places and moments, as many as the weather feeds storms for,
/// each growing into a cell where the food there sets it off. The storms of a patch run into each other and become one.
/// A patch is worked out once, where something asks for it, near players, and is the same whoever asks and whenever.
/// </summary>
public class ConvectiveStorms(ConvectionConfig config, long seed, Globe globe, CellLife life)
{
    private const int TileBlocks = 512;
    private const int CacheLimit = 20000;
    private const int PatchLimit = 8192;
    private const double MetresPerKm = 1000;

    private readonly ConcurrentDictionary<(int X, int Z, long Window), Lazy<ConvectiveStorm[]>> patches = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Hour), StormsNear> nearTile = new(Environment.ProcessorCount, 0);

    private readonly int squaresAcross = Math.Max(1, (int)(config.Merging.WidestKm / config.SeedKm));
    private readonly int slotsLong = Math.Max(1, (int)(config.LongestLifeHours / config.SlotHours));

    private double SquareBlocks => globe.Blocks(config.SeedKm * MetresPerKm);

    private double PatchHours => slotsLong * config.SlotHours;

    /// <summary>The farthest a storm's rain, gust front or chill reaches from where its cells are.</summary>
    private double ReachBlocks => globe.Blocks(Math.Max(life.WidestReachMetres, config.Merging.WidestKm * MetresPerKm / 2));

    public ConvectionHere At(double x, double z, double hours) => Near(x, z, hours).At(x, z, hours, globe.BlockMetres);

    /// <summary>Every storm whose rain, gust front or chill may reach into a rectangle of blocks at some time between two hours.</summary>
    public ConvectiveStorm[] Reaching(double westX, double northZ, double eastX, double southZ, double fromHours, double toHours)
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
    public IEnumerable<ConvectiveStorm> Alive(double x, double z, double hours, double range) =>
        Around(x, z, hours, hours, range).Select(storm => (Storm: storm, Away: Away(storm, x, z, hours))).Where(found => found.Away <= range).OrderBy(found => found.Away).Select(found => found.Storm);

    public void Forget()
    {
        patches.Clear();
        nearTile.Clear();
    }

    /// <summary>How far the nearest of a storm's living downpours, or its light rain, stands from a place.</summary>
    private static double Away(ConvectiveStorm storm, double x, double z, double hours)
    {
        double Distance((double X, double Z) at) => Math.Sqrt((at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z));
        var light = storm.Light is { } falling && falling.Falls(hours) ? Distance(falling.At(hours)) : double.PositiveInfinity;
        return storm.Downpours.Where(cell => cell.IsAlive(hours)).Select(cell => Distance(cell.At(hours))).Append(light).Min();
    }

    private StormsNear Near(double x, double z, double hours)
    {
        if (nearTile.Count > CacheLimit) nearTile.Clear();
        return nearTile.GetOrAdd(((int)Math.Floor(x / TileBlocks), (int)Math.Floor(z / TileBlocks), (long)Math.Floor(hours)), static (tile, field) =>
            StormsNear.Of(field.Reaching(tile.X * TileBlocks, tile.Z * TileBlocks, (tile.X + 1) * TileBlocks, (tile.Z + 1) * TileBlocks, tile.Hour, tile.Hour + 1)), this);
    }

    /// <summary>
    /// The storms that may reach a place, or a range of it, between two hours. A cell moves straight on the wind it was born
    /// in, so the ones born in a few hours come from the stretch of sky that wind crosses over their age.
    /// </summary>
    private IEnumerable<ConvectiveStorm> Around(double x, double z, double fromHours, double toHours, double range)
    {
        var side = squaresAcross * SquareBlocks;
        for (var window = (long)Math.Floor((fromHours - config.LongestLifeHours) / PatchHours); window * PatchHours <= toHours; window++)
        {
            var starts = window * PatchHours;
            ForgetOld(window);
            var youngest = Math.Max(0, fromHours - starts - PatchHours);
            var oldest = Math.Clamp(toHours - starts, youngest, config.LongestLifeHours);
            var middleHours = starts + PatchHours / 2;
            var wind = life.SteeringBlocks(x, z, middleHours);
            var age = (youngest + oldest) / 2;
            var (centreX, centreZ) = (x - wind.X * age, z - wind.Z * age);
            var (halfX, halfZ) = (range + ReachBlocks + Math.Abs(wind.X) * (oldest - youngest) / 2, range + ReachBlocks + Math.Abs(wind.Z) * (oldest - youngest) / 2);
            var drift = Unlike(wind, centreX, centreZ, halfX, halfZ, middleHours) * oldest;
            (halfX, halfZ) = (halfX + drift, halfZ + drift);
            for (var patchX = (int)Math.Floor((centreX - halfX) / side); patchX <= (int)Math.Floor((centreX + halfX) / side); patchX++)
            for (var patchZ = (int)Math.Floor((centreZ - halfZ) / side); patchZ <= (int)Math.Floor((centreZ + halfZ) / side); patchZ++)
            {
                foreach (var storm in Patch(patchX, patchZ, window)) yield return storm;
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

    private ConvectiveStorm[] Patch(int patchX, int patchZ, long window) =>
        patches.GetOrAdd((patchX, patchZ, window), static (key, sky) => new Lazy<ConvectiveStorm[]>(() => sky.Grow(key.X, key.Z, key.Window)), this).Value;

    /// <summary>A patch forgotten is worked out again the same, so all that are older than a window asked for go once there are too many, and all of them if those are not enough.</summary>
    private void ForgetOld(long window)
    {
        if (patches.Count <= PatchLimit) return;
        foreach (var key in patches.Keys.Where(key => key.Window < window)) patches.TryRemove(key, out _);
        if (patches.Count > PatchLimit) patches.Clear();
    }

    /// <summary>The storms of a patch: its cells, in the order they are born, each taking in what it runs into.</summary>
    private ConvectiveStorm[] Grow(int patchX, int patchZ, long window)
    {
        var cells = new List<ConvectiveCell>();
        for (var slot = window * slotsLong; slot < (window + 1) * slotsLong; slot++)
        for (var squareX = patchX * squaresAcross; squareX < (patchX + 1) * squaresAcross; squareX++)
        for (var squareZ = patchZ * squaresAcross; squareZ < (patchZ + 1) * squaresAcross; squareZ++)
        {
            cells.AddRange(Brew(squareX, squareZ, slot));
        }
        var storms = new List<ConvectiveStorm>();
        foreach (var cell in cells.OrderBy(cell => cell.StartHours)) storms.Add(ConvectiveStorm.Of(cell, config, globe.BlockMetres).Gather(storms));
        return [.. storms];
    }

    /// <summary>
    /// The cells a square grows in a slot: as many as the food where and when the seed looks feeds over all of it, the
    /// fraction left over drawn, the first there and the rest at places and moments of their own.
    /// </summary>
    private IEnumerable<ConvectiveCell> Brew(int squareX, int squareZ, long slot)
    {
        var rand = new LCGRandom(seed + 15485863);
        rand.InitPositionSeed(squareX, (int)slot, squareZ);
        (double X, double Z, double Hours) Drawn() =>
            ((squareX + rand.NextDouble()) * SquareBlocks, (squareZ + rand.NextDouble()) * SquareBlocks, (slot + rand.NextDouble()) * config.SlotHours);
        var (x, z, hours) = Drawn();
        var (cell, hosts) = life.Live(x, z, hours);
        if (cell == null) yield break;
        for (var left = hosts + rand.NextDouble(); left >= 1; left--)
        {
            yield return cell.BornAt(x, z, hours);
            (x, z, hours) = Drawn();
        }
    }
}
