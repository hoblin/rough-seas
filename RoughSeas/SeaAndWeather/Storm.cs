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
public sealed record LightRain(double X, double Z, double VelocityX, double VelocityZ, double WidestRadiusMetres, double StartHours, double EndHours, double MmPerHour)
{
    /// <summary>The share of its widest ground it covers over its life.</summary>
    private const double MeanShare = 0.5;

    /// <summary>The widest it grows to bring down an amount of water, mm m², at its rate over its hours.</summary>
    public static double WidestRadius(double water, double mmPerHour, double hours) => Math.Sqrt(water / (MeanShare * mmPerHour * hours * Math.PI));

    public (double X, double Z) At(double hours) => (X + VelocityX * (hours - StartHours), Z + VelocityZ * (hours - StartHours));

    public bool Falls(double hours) => hours >= StartHours && hours < EndHours;

    public double RadiusMetres(double hours) => Falls(hours) ? WidestRadiusMetres * Math.Sqrt(1 - Math.Abs(2 * (hours - StartHours) / (EndHours - StartHours) - 1)) : 0;
}

/// <summary>
/// One storm: a cloud with the downpours in it and the light rain round them. It begins as one chain of cells. Where its
/// gust fronts run into another storm's, or its light rain touches the other's rain, it absorbs that one, and is one storm with all the water of both: downpours alike
/// that touch become one, a harder one stays whole within it, and part of the water falls as light rain round them
/// (Schumacher and Houze 2003).
/// </summary>
public sealed class Storm
{
    private readonly MergingLaw law;
    private readonly double blockMetres;
    private readonly ConvectiveCell[] cells;

    private Storm(MergingLaw law, double blockMetres, (int X, int Z, long Slot, int Index)[] seeds, ConvectiveCell[] cells, ConvectiveCell[] downpours, LightRain? light)
    {
        (this.law, this.blockMetres, this.cells) = (law, blockMetres, cells);
        (Seeds, Downpours, Light) = (seeds, downpours, light);
        BornHours = cells.Min(cell => cell.StartHours);
        DiesHours = cells.Max(cell => cell.EndHours);
    }

    public static Storm From(CellChain chain, MergingLaw law, double blockMetres) => new(law, blockMetres, [chain.Key], chain.Cells, chain.Cells, null);

    /// <summary>The seeds it has grown from, the first its own.</summary>
    public (int X, int Z, long Slot, int Index)[] Seeds { get; }

    public ConvectiveCell[] Downpours { get; }

    public LightRain? Light { get; }

    public double BornHours { get; }

    public double DiesHours { get; }

    /// <summary>What a player knows it as, from what it grew into: a thunderstorm if it is expected to strike, a squall if its gust front raises the wind as a squall does (WMO), else a shower.</summary>
    public ConvectiveKind Kind(ConvectionConfig config) =>
        Downpours.Sum(cell => cell.Strikes) >= 1 ? ConvectiveKind.Thunderstorm
        : Downpours.Max(cell => cell.StrongestGustMps) >= config.SquallRiseMps ? ConvectiveKind.Squall : ConvectiveKind.Shower;

    /// <summary>Takes in every storm it runs into among those round it, one after another as it grows, and takes them out from among them.</summary>
    /// <returns>The storm it has grown into.</returns>
    public Storm Gather(ICollection<Storm> around)
    {
        var grown = this;
        while (around.FirstOrDefault(grown.Meets) is { } met)
        {
            around.Remove(met);
            grown = grown.Absorb(met);
        }
        return grown;
    }

    /// <summary>Whether its gust fronts run into the other's or the light rain of either touches the other's rain, and the two together are no wider than a storm grows.</summary>
    public bool Meets(Storm other) =>
        BornHours < other.DiesHours && other.BornHours < DiesHours
        && (cells.Any(mine => other.cells.Any(theirs => Collide(mine, theirs))) || Covers(other) || other.Covers(this))
        && Spans(other) <= law.WidestKm;

    /// <summary>Takes in another storm: all its downpours, and all its water.</summary>
    public Storm Absorb(Storm other)
    {
        ConvectiveCell[] all = [.. cells, .. other.cells];
        var downpours = new List<ConvectiveCell>();
        foreach (var cell in all.OrderByDescending(cell => cell.Water))
        {
            var alike = downpours.FindIndex(held => Touch(held, cell) && held.PeakMmPerHour <= law.AlikeWithin * cell.PeakMmPerHour && cell.PeakMmPerHour <= law.AlikeWithin * held.PeakMmPerHour);
            if (alike < 0) downpours.Add(cell);
            else downpours[alike] = downpours[alike].With(cell);
        }
        var light = LightOf(all);
        return new Storm(law, blockMetres, [.. Seeds, .. other.Seeds], all, [.. downpours.Select(cell => cell with { PeakMmPerHour = cell.PeakMmPerHour * (1 - law.LightShareOfWater) })], light);
    }

    /// <summary>Its light rain: a measured share of its water, at the rate such rain falls, while any of its downpours rains, over as much ground as that water covers.</summary>
    private LightRain LightOf(ConvectiveCell[] all)
    {
        var (starts, ends) = (all.Min(cell => cell.RainHours), all.Max(cell => cell.EndHours));
        var water = all.Sum(cell => cell.Water);
        (double X, double Z) Mean(Func<ConvectiveCell, (double X, double Z)> of) =>
            (all.Sum(cell => of(cell).X * cell.Water) / water, all.Sum(cell => of(cell).Z * cell.Water) / water);
        var middle = Mean(cell => cell.At(starts));
        var velocity = Mean(cell => (cell.VelocityX, cell.VelocityZ));
        var widest = LightRain.WidestRadius(law.LightShareOfWater * water, law.LightMmPerHour, ends - starts);
        return new LightRain(middle.X, middle.Z, velocity.X, velocity.Z, widest, starts, ends, law.LightMmPerHour);
    }

    private double Spans(Storm other)
    {
        const double metresPerKm = 1000;
        return cells.Max(mine => other.cells.Max(theirs =>
        {
            var hours = Math.Max(mine.StartHours, theirs.StartHours);
            return Metres(mine.At(hours), theirs.At(hours));
        })) / metresPerKm;
    }

    private bool Collide(ConvectiveCell a, ConvectiveCell b) => Together(a, b) is { } hours && Metres(a.At(hours), b.At(hours)) < a.SpreadMetres(hours) + b.SpreadMetres(hours);

    /// <summary>Whether its light rain, at its widest or as one of the other's downpours falls, touches the other's rain.</summary>
    private bool Covers(Storm other)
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
    public static readonly StormsNear None = new([], []);

    public static StormsNear Of(IEnumerable<Storm> storms)
    {
        var all = storms.ToArray();
        return new([.. all.SelectMany(storm => storm.Downpours)], [.. all.Select(storm => storm.Light).OfType<LightRain>()]);
    }

    public ConvectionHere At(double x, double z, double hours, double blockMetres)
    {
        double rain = 0, gustX = 0, gustZ = 0, flashes = 0, cooling = 0;
        foreach (var cell in Downpours)
        {
            if (!cell.IsAlive(hours)) continue;
            var (cellX, cellZ) = cell.At(hours);
            var (east, south) = ((x - cellX) * blockMetres, (z - cellZ) * blockMetres);
            if (east * east + south * south > cell.ReachMetres * cell.ReachMetres) continue;
            var metres = Math.Sqrt(east * east + south * south);
            rain += cell.RainMmPerHour(metres, hours);
            flashes += cell.Flashes(metres, hours);
            cooling = Math.Max(cooling, cell.Cooling(metres, hours));
            var (outX, outZ) = cell.Outflow(east, south, hours);
            (gustX, gustZ) = (gustX + outX, gustZ + outZ);
        }
        foreach (var light in Light)
        {
            if (!light.Falls(hours)) continue;
            var (middleX, middleZ) = light.At(hours);
            var (east, south) = ((x - middleX) * blockMetres, (z - middleZ) * blockMetres);
            if (east * east + south * south <= light.RadiusMetres(hours) * light.RadiusMetres(hours)) rain += light.MmPerHour;
        }
        return new ConvectionHere(rain, gustX, gustZ, flashes, cooling);
    }
}
