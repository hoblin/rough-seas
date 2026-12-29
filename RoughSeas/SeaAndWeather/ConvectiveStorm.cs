using System;
using System.Collections.Generic;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

public class MergingLaw
{
    public double LightShareOfWater;
    public double LightMmPerHour;
    public double WidestKm;
    public double AlikeWithin;
}

/// <summary>
/// The wide, light and even rain that a storm grown of several leaves round its downpours: a disc that moves with it,
/// whose ground grows evenly to the middle of its life and shrinks evenly after. Blocks, game hours and metres.
/// </summary>
/// <param name="CloudKgPerSquareMetre">The water the cloud it falls from holds over a square metre.</param>
public sealed record LightRain(double X, double Z, double VelocityX, double VelocityZ, double WidestRadiusMetres, double StartHours, double EndHours, double MmPerHour,
    double CloudKgPerSquareMetre = 0)
{
    /// <summary>The share of its widest ground it covers over its life.</summary>
    private const double MeanShare = 0.5;

    /// <summary>How wide it grows, and how hard it falls, to bring down an amount of water, mm m², over its hours: at a rate, unless that needs more ground than the widest.</summary>
    public static (double RadiusMetres, double MmPerHour) Of(double water, double mmPerHour, double hours, double widestMetres)
    {
        double Ground(double metres) => MeanShare * Math.PI * metres * metres;
        var metres = Math.Min(widestMetres, Math.Sqrt(water / (mmPerHour * hours) / Ground(1)));
        return (metres, water / (hours * Ground(metres)));
    }

    public (double X, double Z) At(double hours) => (X + VelocityX * (hours - StartHours), Z + VelocityZ * (hours - StartHours));

    public bool Falls(double hours) => hours >= StartHours && hours < EndHours;

    public double RadiusMetres(double hours) => Falls(hours) ? WidestRadiusMetres * Math.Sqrt(1 - Math.Abs(2 * (hours - StartHours) / (EndHours - StartHours) - 1)) : 0;
}

/// <summary>
/// One storm: a cloud with the downpours in it and the light rain round them. It begins as one cell. Where its
/// gust fronts run into another storm's, or its light rain touches the other's rain, it absorbs that one, and is one storm with all the water of both: downpours alike
/// that touch become one, a harder one stays whole within it, and part of the water falls as light rain round them
/// (Schumacher and Houze 2003).
/// </summary>
public sealed class ConvectiveStorm
{
    private const double MetresPerKm = 1000;

    private readonly ConvectionConfig config;
    private readonly double blockMetres;
    private readonly ConvectiveCell[] cells;

    private ConvectiveStorm(ConvectionConfig config, double blockMetres, ConvectiveCell[] cells, ConvectiveCell[] downpours, LightRain? light)
    {
        (this.config, this.blockMetres, this.cells) = (config, blockMetres, cells);
        (Downpours, Light) = (downpours, light);
        BornHours = cells.Min(cell => cell.StartHours);
        DiesHours = cells.Max(cell => cell.EndHours);
    }

    public static ConvectiveStorm Of(ConvectiveCell cell, ConvectionConfig config, double blockMetres) => new(config, blockMetres, [cell], [cell], null);

    /// <summary>How many cells it has grown of.</summary>
    public int CellCount => cells.Length;

    public ConvectiveCell[] Downpours { get; }

    public LightRain? Light { get; }

    public double BornHours { get; }

    public double DiesHours { get; }

    /// <summary>What a player knows it as, from what it grew into: a thunderstorm if it is expected to strike, a squall if its gust front raises the wind as a squall does (WMO), else a shower.</summary>
    public ConvectiveKind Kind =>
        Downpours.Sum(cell => cell.Strikes) >= 1 ? ConvectiveKind.Thunderstorm
        : Downpours.Max(cell => cell.StrongestGustMps) >= config.SquallRiseMps ? ConvectiveKind.Squall : ConvectiveKind.Shower;

    /// <summary>Takes in every storm it runs into among those round it, one after another as it grows, and takes them out from among them.</summary>
    /// <returns>The storm it has grown into.</returns>
    public ConvectiveStorm Gather(ICollection<ConvectiveStorm> around)
    {
        var grown = this;
        while (around.FirstOrDefault(grown.Meets) is { } met)
        {
            around.Remove(met);
            grown = grown.Absorb(met);
        }
        return grown;
    }

    /// <summary>Whether its gust fronts run into the other's or the light rain of either touches the other's rain.</summary>
    public bool Meets(ConvectiveStorm other) =>
        BornHours < other.DiesHours && other.BornHours < DiesHours
        && (cells.Any(mine => other.cells.Any(theirs => Collide(mine, theirs))) || Covers(other) || other.Covers(this));

    /// <summary>Takes in another storm: all its downpours, and all its water.</summary>
    public ConvectiveStorm Absorb(ConvectiveStorm other)
    {
        ConvectiveCell[] all = [.. cells, .. other.cells];
        var downpours = new List<ConvectiveCell>();
        foreach (var cell in all.OrderByDescending(cell => cell.Water))
        {
            var alike = downpours.FindIndex(held => Touch(held, cell) && held.PeakMmPerHour <= config.Merging.AlikeWithin * cell.PeakMmPerHour && cell.PeakMmPerHour <= config.Merging.AlikeWithin * held.PeakMmPerHour);
            if (alike < 0) downpours.Add(cell);
            else downpours[alike] = downpours[alike].With(cell);
        }
        return new ConvectiveStorm(config, blockMetres, all, [.. downpours.Select(cell => cell with { PeakMmPerHour = cell.PeakMmPerHour * (1 - config.Merging.LightShareOfWater) })], LightOf(all));
    }

    /// <summary>Its light rain: a measured share of its water, at the rate such rain falls, while any of its downpours rains, over as much ground as that water covers; harder where that is wider than such rain is.</summary>
    private LightRain LightOf(ConvectiveCell[] all)
    {
        var (starts, ends) = (all.Min(cell => cell.RainHours), all.Max(cell => cell.EndHours));
        var water = all.Sum(cell => cell.Water);
        (double X, double Z) Mean(Func<ConvectiveCell, (double X, double Z)> of) =>
            (all.Sum(cell => of(cell).X * cell.Water) / water, all.Sum(cell => of(cell).Z * cell.Water) / water);
        var middle = Mean(cell => cell.At(starts));
        var velocity = Mean(cell => (cell.VelocityX, cell.VelocityZ));
        var falls = LightRain.Of(config.Merging.LightShareOfWater * water, config.Merging.LightMmPerHour, ends - starts, config.Merging.WidestKm * MetresPerKm / 2);
        // A cloud rains in proportion to the water it holds (Kessler 1969), so the light rain's cloud holds the downpours' water by the ratio of their rain.
        var cloud = all.Sum(cell => cell.Water * cell.CloudKgPerSquareMetre * falls.MmPerHour / cell.PeakMmPerHour) / water;
        return new LightRain(middle.X, middle.Z, velocity.X, velocity.Z, falls.RadiusMetres, starts, ends, falls.MmPerHour, cloud);
    }

    /// <summary>Whether the gust front of either reaches the other's, or its cloud while that still grows, before the first of them is gone.</summary>
    private bool Collide(ConvectiveCell a, ConvectiveCell b)
    {
        var last = Math.Min(a.EndHours, b.EndHours);
        return last > Math.Max(a.StartHours, b.StartHours) && last > Math.Min(a.RainHours, b.RainHours)
            && Metres(a.At(last), b.At(last)) < a.SpreadMetres(last) + b.SpreadMetres(last);
    }

    /// <summary>Whether its light rain, at its widest or as one of the other's downpours falls, touches the other's rain.</summary>
    private bool Covers(ConvectiveStorm other)
    {
        if (Light is not { } light) return false;
        bool Reaches((double X, double Z) at, double radiusMetres, double hours) => light.Falls(hours) && Metres(light.At(hours), at) < light.RadiusMetres(hours) + radiusMetres;
        var widest = (light.StartHours + light.EndHours) / 2;
        return other.Light is { } theirs && theirs.Falls(widest) && Reaches(theirs.At(widest), theirs.RadiusMetres(widest), widest)
            || other.cells.Any(cell => Reaches(cell.At(cell.CutHours), cell.RadiusMetres, cell.CutHours));
    }

    private bool Touch(ConvectiveCell a, ConvectiveCell b) => Together(a, b) is { } hours && Metres(a.At(hours), b.At(hours)) < a.RadiusMetres + b.RadiusMetres;

    /// <summary>The last hour both rain, if they rain together at all.</summary>
    private static double? Together(ConvectiveCell a, ConvectiveCell b)
    {
        var last = Math.Min(a.EndHours, b.EndHours);
        return last > Math.Max(a.RainHours, b.RainHours) ? last : null;
    }

    private double Metres((double X, double Z) a, (double X, double Z) b) => blockMetres * Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
}

/// <summary>
/// The storms round a place and what they do there: a pure function of them, the place and the time, so the server's model
/// and every map holding the same storms give the same rain, gusts, chill and strikes.
/// </summary>
public sealed record StormsNear(ConvectiveCell[] Downpours, LightRain[] Light)
{
    private readonly double[] reachesMetres = [.. Downpours.Select(cell => cell.ReachMetres)];

    public static readonly StormsNear None = new([], []);

    public static StormsNear Of(IEnumerable<ConvectiveStorm> storms)
    {
        var all = storms.ToArray();
        return new([.. all.SelectMany(storm => storm.Downpours)], [.. all.Select(storm => storm.Light).OfType<LightRain>()]);
    }

    public ConvectionHere At(double x, double z, double hours, double blockMetres)
    {
        double rain = 0, gustX = 0, gustZ = 0, strikes = 0, cooling = 0;
        for (var i = 0; i < Downpours.Length; i++)
        {
            var cell = Downpours[i];
            if (!cell.IsAlive(hours)) continue;
            var (cellX, cellZ) = cell.At(hours);
            var (east, south) = ((x - cellX) * blockMetres, (z - cellZ) * blockMetres);
            if (east * east + south * south > reachesMetres[i] * reachesMetres[i]) continue;
            var metres = Math.Sqrt(east * east + south * south);
            rain += cell.RainMmPerHour(metres, hours);
            strikes += cell.StrikesAt(metres, hours);
            cooling = Math.Max(cooling, cell.Cooling(metres, hours));
            var (outX, outZ) = cell.Outflow(east, south, hours);
            (gustX, gustZ) = (gustX + outX, gustZ + outZ);
        }
        foreach (var light in Light)
        {
            if (!light.Falls(hours)) continue;
            var (middleX, middleZ) = light.At(hours);
            var (east, south) = ((x - middleX) * blockMetres, (z - middleZ) * blockMetres);
            var radius = light.RadiusMetres(hours);
            if (east * east + south * south <= radius * radius) rain += light.MmPerHour;
        }
        return new ConvectionHere(rain, gustX, gustZ, strikes, cooling);
    }

    /// <summary>The clouds of the storms over a place, or as far round it as a margin: the tallest tower whose cloud stands there, and the sheet its light rain falls from.</summary>
    public StormCloud CloudAt(double x, double z, double hours, double blockMetres, double marginMetres = 0)
    {
        var (tower, towerKg, sheetKg) = (0.0, 0.0, 0.0);
        foreach (var cell in Downpours)
        {
            if (!cell.IsAlive(hours)) continue;
            var (cellX, cellZ) = cell.At(hours);
            var (east, south) = ((x - cellX) * blockMetres, (z - cellZ) * blockMetres);
            var reach = cell.RadiusMetres + marginMetres;
            if (east * east + south * south > reach * reach) continue;
            var top = cell.TowerMetres(hours);
            if (top > tower) (tower, towerKg) = (top, cell.CloudKgPerSquareMetre);
        }
        foreach (var light in Light)
        {
            if (!light.Falls(hours)) continue;
            var (middleX, middleZ) = light.At(hours);
            var (east, south) = ((x - middleX) * blockMetres, (z - middleZ) * blockMetres);
            var radius = light.RadiusMetres(hours) + marginMetres;
            if (light.RadiusMetres(hours) > 0 && east * east + south * south <= radius * radius) sheetKg = Math.Max(sheetKg, light.CloudKgPerSquareMetre);
        }
        return new StormCloud(tower, towerKg, sheetKg);
    }
}

/// <param name="TowerMetres">How tall the tower over the place stands, none where none does.</param>
/// <param name="TowerKgPerSquareMetre">The water that tower holds over a square metre.</param>
/// <param name="SheetKgPerSquareMetre">The water of the cloud a storm's light rain falls from over the place.</param>
public readonly record struct StormCloud(double TowerMetres, double TowerKgPerSquareMetre, double SheetKgPerSquareMetre);
