using System;
using RoughSeas.Climate;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public class StormField
{
    private const int TileSize = 512;
    private const int AreaSize = 8192;
    private const int WindowHours = 12;
    private const int CacheLimit = 20000;

    private readonly long seed;
    private readonly SeaWeatherConfig config;
    private readonly WorldClimate climate;
    private readonly PrevailingWinds prevailing;
    private readonly Func<double, double, bool> isSea;
    private readonly double hoursPerYear;
    private readonly double blockMetres;
    private readonly Func<double, double, double, double>? seasonalCelsius;
    // A fixed lock count keeps Count, checked on every miss, cheap: by default the locks grow with the table and Count takes them all.
    private Storm[] staged = [];
    private readonly ConcurrentDictionary<(int Type, int CellX, int CellZ, long Slot), Storm?> born = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int TileX, int TileZ, long Hour), Storm[]> nearTile = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int TileX, int TileZ, long Window), Storm[]> windowTile = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int AreaX, int AreaZ, long Window), Storm[]> windowArea = new(Environment.ProcessorCount, 0);

    public StormField(long seed, SeaWeatherConfig config, WorldClimate climate, PrevailingWinds prevailing, Func<double, double, bool> isSea, double hoursPerYear, double blockMetres,
        Func<double, double, double, double>? seasonalCelsius = null)
    {
        this.seed = seed;
        this.config = config;
        this.climate = climate;
        this.prevailing = prevailing;
        this.isSea = isSea;
        this.hoursPerYear = hoursPerYear;
        this.blockMetres = blockMetres;
        this.seasonalCelsius = seasonalCelsius;
    }

    public double? Gradient(double x, double z, double hours)
    {
        if (seasonalCelsius == null) return null;
        var span = config.Storm.GradientSpanKm * 1000 / blockMetres;
        return Math.Abs(seasonalCelsius(x, z - span, hours) - seasonalCelsius(x, z + span, hours)) / (2 * config.Storm.GradientSpanKm) * 1000;
    }

    /// <summary>
    /// A storm put over a point by hand at the peak of its life, beside those the seed brews; held in memory only, gone on
    /// restart or <see cref="Unstage"/>. A cyclone stands still, so the sea under it has built for half its life; a storm
    /// whose wind is its own motion travels the prevailing track, or it would blow nothing.
    /// </summary>
    public Storm Stage(string code, double x, double z, double hours, double? peakMps, double? radius)
    {
        var stormType = config.Storms.First(type => type.Code == code);
        var lifetime = stormType.LifetimeHours.Max;
        var (towardX, towardZ) = Compass.Toward(prevailing.TowardRadians(z));
        var speed = stormType.Cyclonic ? 0 : Blocks(stormType.SpeedKmPerHour.Lerp(0.5));
        var storm = new Storm
        {
            Type = stormType,
            Shape = config.Storm,
            BornHours = hours - lifetime / 2,
            LifetimeHours = lifetime,
            OriginX = x - towardX * speed * lifetime / 2,
            OriginZ = z - towardZ * speed * lifetime / 2,
            VelocityX = towardX * speed,
            VelocityZ = towardZ * speed,
            Radius = radius ?? Blocks(stormType.RadiusKm.Lerp(0.5)),
            PeakMps = peakMps ?? stormType.PeakMps.Max,
            Northern = prevailing.LatitudeDegrees(z) >= 0
        };
        staged = [.. staged, storm];
        Forget();
        return storm;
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
        windowTile.Clear();
        windowArea.Clear();
    }

    public Storm[] Near(double x, double z, double hours)
    {
        var key = ((int)Math.Floor(x / TileSize), (int)Math.Floor(z / TileSize), (long)Math.Floor(hours));
        if (nearTile.TryGetValue(key, out var storms)) return storms;
        if (nearTile.Count > CacheLimit) nearTile.Clear();
        return nearTile.GetOrAdd(key, static (tile, field) =>
            Reaching(tile.TileX, tile.TileZ, TileSize, tile.Hour, tile.Hour + 1, field.InWindow(tile.TileX, tile.TileZ, tile.Hour)), this);
    }

    public IEnumerable<Storm> Active(double x, double z, double hours, double range) =>
        Candidates(x, z, hours, hours, range)
            .Where(storm => storm.IsActive(hours))
            .Where(storm => Distance(storm.CentreAt(hours), x, z) <= range + storm.Radius);

    public IEnumerable<Storm> Brewed(string? code, double x, double z, double fromHours, double toHours, double range) =>
        Candidates(x, z, fromHours, toHours, range, code)
            .Where(storm => storm.BornHours >= fromHours && storm.BornHours <= toHours)
            .Where(storm => Distance((storm.OriginX, storm.OriginZ), x, z) <= range)
            .Distinct();

    public IEnumerable<StormPass> Passing(string? code, double x, double z, double halfSize, double fromHours, double toHours) =>
        Candidates(x, z, fromHours, toHours, halfSize * Math.Sqrt(2), code)
            .Where(storm => storm.BornHours <= toHours && storm.DiesHours >= fromHours)
            .Distinct()
            .Select(storm => storm.Over(x, z, halfSize, fromHours, toHours))
            .OfType<StormPass>()
            .OrderBy(pass => pass.FromHours);

    private Storm[] InWindow(int tileX, int tileZ, long hour)
    {
        var key = (tileX, tileZ, (long)Math.Floor((double)hour / WindowHours));
        if (windowTile.TryGetValue(key, out var storms)) return storms;
        if (windowTile.Count > CacheLimit) windowTile.Clear();
        return windowTile.GetOrAdd(key, static (tile, field) =>
        {
            var areaX = (int)Math.Floor((double)tile.TileX * TileSize / AreaSize);
            var areaZ = (int)Math.Floor((double)tile.TileZ * TileSize / AreaSize);
            var from = tile.Window * WindowHours;
            return Reaching(tile.TileX, tile.TileZ, TileSize, from, from + WindowHours, field.InArea(areaX, areaZ, tile.Window));
        }, this);
    }

    private Storm[] InArea(int areaX, int areaZ, long window)
    {
        var key = (areaX, areaZ, window);
        if (windowArea.TryGetValue(key, out var storms)) return storms;
        if (windowArea.Count > CacheLimit) windowArea.Clear();
        return windowArea.GetOrAdd(key, static (area, field) =>
        {
            var from = area.Window * WindowHours;
            var candidates = field.Candidates(Centre(area.AreaX, AreaSize), Centre(area.AreaZ, AreaSize), from, from + WindowHours, Reach(AreaSize));
            return Reaching(area.AreaX, area.AreaZ, AreaSize, from, from + WindowHours, candidates);
        }, this);
    }

    private static Storm[] Reaching(int tileX, int tileZ, int size, double fromHours, double toHours, IEnumerable<Storm> candidates) =>
        candidates
            .Where(storm => storm.BornHours <= toHours && storm.DiesHours >= fromHours)
            .Where(storm => TrackDistance(storm, Centre(tileX, size), Centre(tileZ, size), Math.Max(fromHours, storm.BornHours), Math.Min(toHours, storm.DiesHours)) <= storm.Radius + Reach(size))
            .ToArray();

    private static double Reach(int size) => size * Math.Sqrt(0.5);

    private static double TrackDistance(Storm storm, double x, double z, double fromHours, double toHours)
    {
        var (startX, startZ) = storm.CentreAt(fromHours);
        var (endX, endZ) = storm.CentreAt(toHours);
        var trackX = endX - startX;
        var trackZ = endZ - startZ;
        var length = trackX * trackX + trackZ * trackZ;
        var along = length > 0 ? Math.Clamp(((x - startX) * trackX + (z - startZ) * trackZ) / length, 0, 1) : 0;
        return Distance((startX + trackX * along, startZ + trackZ * along), x, z);
    }

    private static double Centre(int tile, int size) => (tile + 0.5) * size;

    private IEnumerable<Storm> Candidates(double x, double z, double fromHours, double toHours, double range, string? code = null)
    {
        if (born.Count > CacheLimit) born.Clear();
        for (var type = 0; type < config.Storms.Length; type++)
        {
            var stormType = config.Storms[type];
            if (code != null && stormType.Code != code) continue;
            var reach = Blocks(stormType.LifetimeHours.Max * stormType.SpeedKmPerHour.Max + stormType.RadiusKm.Max) + range;
            var firstSlot = (long)Math.Floor((fromHours - stormType.LifetimeHours.Max) / stormType.SlotHours);
            var lastSlot = (long)Math.Floor(toHours / stormType.SlotHours);
            for (var cellX = Cell(x - reach, stormType); cellX <= Cell(x + reach, stormType); cellX++)
            for (var cellZ = Cell(z - reach, stormType); cellZ <= Cell(z + reach, stormType); cellZ++)
            for (var slot = firstSlot; slot <= lastSlot; slot++)
            {
                var storm = born.GetOrAdd((type, cellX, cellZ, slot), static (key, field) => field.Brew(key.Type, key.CellX, key.CellZ, key.Slot), this);
                if (storm != null) yield return storm;
            }
        }
        foreach (var storm in staged)
        {
            if (code == null || storm.Code == code) yield return storm;
        }
    }

    private Storm? Brew(int type, int cellX, int cellZ, long slot)
    {
        var stormType = config.Storms[type];
        var rand = new LCGRandom(seed + 7919L * (type + 1));
        rand.InitPositionSeed(cellX, (int)slot, cellZ);
        if (rand.NextDouble() >= BirthChance(stormType)) return null;

        var originX = (cellX + rand.NextDouble()) * Blocks(stormType.CellKm);
        var originZ = (cellZ + rand.NextDouble()) * Blocks(stormType.CellKm);
        var bornHours = (slot + rand.NextDouble()) * stormType.SlotHours;
        var northern = prevailing.LatitudeDegrees(originZ) >= 0;
        var likelihood = Likelihood(stormType, originX, originZ, bornHours, northern);
        var roll = rand.NextDouble();
        if (roll >= likelihood || roll >= likelihood * BirthShare(stormType, originX, originZ)) return null;

        var track = prevailing.TowardRadians(originZ) + (rand.NextDouble() * 2 - 1) * config.Storm.TrackSpreadDegrees * GameMath.DEG2RAD_DOUBLE;
        var (towardX, towardZ) = Compass.Toward(track);
        var speed = Blocks(stormType.SpeedKmPerHour.Lerp(rand.NextDouble()));
        return new Storm
        {
            Type = stormType,
            Shape = config.Storm,
            BornHours = bornHours,
            LifetimeHours = stormType.LifetimeHours.Lerp(rand.NextDouble()),
            OriginX = originX,
            OriginZ = originZ,
            VelocityX = towardX * speed,
            VelocityZ = towardZ * speed,
            Radius = Blocks(stormType.RadiusKm.Lerp(rand.NextDouble())),
            PeakMps = Peak(stormType, stormType.PeakMps.Draw(rand.NextDouble(), rand.NextDouble()), originX, originZ, bornHours),
            Northern = northern
        };
    }

    private double Likelihood(StormTypeConfig stormType, double x, double z, double hours, bool northern)
    {
        var (celsius, rainfall) = climate.At(x, z);
        var yearFraction = (hours / hoursPerYear % 1 + 1) % 1;
        var month = ((int)(yearFraction * 12) + (northern ? 0 : 6)) % 12;
        return (stormType.Latitude?.Weight(Math.Abs(prevailing.LatitudeDegrees(z))) ?? 1)
            * (stormType.Temperature?.Weight(celsius) ?? 1)
            * Math.Pow(rainfall, stormType.RainfallExponent)
            * stormType.MonthlyWeight[month];
    }

    private double Peak(StormTypeConfig stormType, double drawn, double x, double z, double hours)
    {
        if (stormType.StrengthByGradient is not { } byGradient || Gradient(x, z, hours) is not { } gradient) return drawn;
        var scaled = drawn * Math.Pow(gradient / byGradient.ReferenceCelsiusPer1000Km, byGradient.Exponent);
        return Math.Clamp(scaled, stormType.PeakMps.Min, stormType.PeakMps.Max);
    }

    private double BirthChance(StormTypeConfig stormType)
    {
        return stormType.BirthsPerMillionKm2PerDay * stormType.CellKm * stormType.CellKm / 1e6 * stormType.SlotHours / 24;
    }

    private double BirthShare(StormTypeConfig stormType, double x, double z) => isSea(x, z) ? 1 : stormType.OverLand;

    private int Cell(double coordinate, StormTypeConfig stormType) => (int)Math.Floor(coordinate / Blocks(stormType.CellKm));

    private double Blocks(double km) => km * 1000 / blockMetres;

    private static double Distance((double X, double Z) centre, double x, double z) =>
        Math.Sqrt((centre.X - x) * (centre.X - x) + (centre.Z - z) * (centre.Z - z));
}
