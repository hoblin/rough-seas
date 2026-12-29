using System;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// One convective cell, a cloud of deep convection from its tower rising to its rain running out (Byers and Braham's three stages).
/// Positions are blocks, times game hours, sizes metres.
/// </summary>
/// <param name="VelocityX">How fast it moves, blocks an hour toward east.</param>
/// <param name="RainHours">When its rain reaches the ground and its downburst begins.</param>
/// <param name="CutHours">When its gust front has spread over the boundary-layer air it feeds on, and its updraft is cut off.</param>
/// <param name="EndHours">When the last of its rain reaches the ground.</param>
/// <param name="PeakMmPerHour">Its rain under its middle while it is mature.</param>
/// <param name="GustConstant">A in the gust front's speed A R^(-1/3), m^(4/3)/s.</param>
/// <param name="GustDepthMetres">How deep its gust front is as it cuts the updraft off: how high it lifts the air ahead.</param>
/// <param name="ColdKelvin">How much colder than the surface air its outflow reaches the ground.</param>
/// <param name="FlashesPerMinute">The flashes that strike the ground a minute while it is mature.</param>
/// <param name="StabilisesKelvin">How much the latent heat of its rain warms the column over the fuel area it draws on.</param>
public sealed record ConvectiveCell(
    double X,
    double Z,
    double StartHours,
    double VelocityX,
    double VelocityZ,
    double RadiusMetres,
    double FuelMetres,
    double RainHours,
    double CutHours,
    double EndHours,
    double PeakMmPerHour,
    double GustConstant,
    double GustDepthMetres,
    double ColdKelvin,
    double FlashesPerMinute,
    double TopMetres,
    double StabilisesKelvin)
{
    private const double SecondsPerHour = 3600;
    private const double MinutesPerHour = 60;
    private const double SquareMetresPerSquareKm = 1e6;

    /// <summary>A front that slows as the cube root of its radius spreads so that its radius to this power grows evenly: dR/dt = A R^(-1/3).</summary>
    private const double SpreadPower = 4.0 / 3;

    /// <summary>How many of its radii out its rain and lightning are still counted.</summary>
    public const double FootprintRadii = 3;

    public (double X, double Z) At(double hours) => (X + VelocityX * (hours - StartHours), Z + VelocityZ * (hours - StartHours));

    public bool IsAlive(double hours) => hours >= StartHours && hours < EndHours;

    /// <summary>The share of its rain and lightning that falls at a distance from its middle, a Gaussian over its own radius.</summary>
    public double Footprint(double metres) => Math.Exp(-metres * metres / (RadiusMetres * RadiusMetres));

    /// <summary>How much of its rain, and the downburst its rain drives, still falls: all of it while mature, dying away as it rains out (Byers and Braham's dissipating stage).</summary>
    public double Falling(double hours) =>
        hours < RainHours || hours >= EndHours ? 0 : hours < CutHours ? 1 : (EndHours - hours) / (EndHours - CutHours);

    public double RainMmPerHour(double metres, double hours) => PeakMmPerHour * Falling(hours) * Footprint(metres);

    /// <summary>Ground strikes a square kilometre an hour.</summary>
    public double Flashes(double metres, double hours) =>
        hours >= RainHours && hours < CutHours ? FlashesPerMinute * MinutesPerHour / (Math.PI * RadiusMetres * RadiusMetres / SquareMetresPerSquareKm) * Footprint(metres) : 0;

    /// <summary>How far its gust front has spread from its middle: dR/dt = A R^(-1/3) from its own radius as the rain begins.</summary>
    public double GustFrontMetres(double hours)
    {
        if (hours < RainHours || hours >= EndHours || GustConstant <= 0) return 0;
        return FrontMetres(hours);
    }

    private double FrontMetres(double hours) => FrontMetres(RadiusMetres, GustConstant, hours - RainHours);

    private static double FrontMetres(double radiusMetres, double gustConstant, double sinceRainHours) =>
        Math.Pow(Math.Pow(radiusMetres, SpreadPower) + SpreadPower * gustConstant * sinceRainHours * SecondsPerHour, 1 / SpreadPower);

    /// <summary>How long a gust front takes from one radius to another.</summary>
    public static double SpreadHours(double fromMetres, double toMetres, double gustConstant) =>
        (Math.Pow(toMetres, SpreadPower) - Math.Pow(fromMetres, SpreadPower)) / (SpreadPower * gustConstant) / SecondsPerHour;

    public double GustFrontMps(double hours) => GustFrontMetres(hours) is > 0 and var front ? GustConstant / Math.Cbrt(front) : 0;

    /// <summary>The fastest its outflow blows, as its gust front leaves its rain.</summary>
    public double StrongestGustMps => GustConstant > 0 ? GustConstant / Math.Cbrt(RadiusMetres) : 0;

    /// <summary>The ground strikes it is expected to bring over its life.</summary>
    public double Strikes => FlashesPerMinute * (CutHours - RainHours) * MinutesPerHour;

    public double FuelArea => Math.PI * FuelMetres * FuelMetres;

    /// <summary>The ground its rain counts for, m²: a Gaussian's over its radius.</summary>
    public double RainArea => Math.PI * RadiusMetres * RadiusMetres;

    /// <summary>All the water it rains, mm m².</summary>
    public double Water => PeakMmPerHour * RainArea * RainsFully;

    /// <summary>How many hours of its hardest rain its rain comes to.</summary>
    private double RainsFully => CutHours - RainHours + (EndHours - CutHours) / 2;

    /// <summary>It and another as one downpour: the ground and the water of both, for as long as either rained, blowing and striking as the two did.</summary>
    public ConvectiveCell With(ConvectiveCell other)
    {
        var strikes = Strikes + other.Strikes;
        var one = this with
        {
            RadiusMetres = Math.Sqrt(RadiusMetres * RadiusMetres + other.RadiusMetres * other.RadiusMetres),
            FuelMetres = Math.Sqrt(FuelMetres * FuelMetres + other.FuelMetres * other.FuelMetres),
            RainHours = Math.Min(RainHours, other.RainHours),
            CutHours = Math.Max(CutHours, other.CutHours),
            EndHours = Math.Max(EndHours, other.EndHours),
            GustConstant = Math.Max(GustConstant, other.GustConstant),
            ColdKelvin = Math.Max(ColdKelvin, other.ColdKelvin),
            TopMetres = Math.Max(TopMetres, other.TopMetres)
        };
        return one with { PeakMmPerHour = (Water + other.Water) / (one.RainArea * one.RainsFully), FlashesPerMinute = strikes / ((one.CutHours - one.RainHours) * MinutesPerHour) };
    }

    /// <summary>How far its outflow has spread by an hour, its rain at least.</summary>
    public double SpreadMetres(double hours) => GustConstant > 0 ? FrontMetres(hours) : RadiusMetres;

    /// <summary>The instability it takes from the air it draws on, K m²: the warming of its rain over its fuel area.</summary>
    public double Spends => StabilisesKelvin * FuelArea;

    /// <summary>The farthest from its middle its rain, gust front or chill reaches over its life.</summary>
    public double ReachMetres => Math.Max(FootprintRadii * RadiusMetres, SpreadMetres(EndHours));

    /// <summary>How much colder its outflow makes the air at a place: none ahead of its gust front, growing to all of its chill over its own radius behind it.</summary>
    public double Cooling(double metres, double hours) =>
        GustFrontMetres(hours) is > 0 and var front ? ColdKelvin * Falling(hours) * Math.Clamp((front - metres) / RadiusMetres, 0, 1) : 0;

    /// <summary>Its outflow at a place, m/s: radial, at the gust front's speed out to the front, slowing to nothing under its middle, and dying away with its rain.</summary>
    public (double X, double Z) Outflow(double eastMetres, double southMetres, double hours)
    {
        var front = GustFrontMetres(hours);
        var metres = Math.Sqrt(eastMetres * eastMetres + southMetres * southMetres);
        if (front <= 0 || metres > front || metres <= 0) return (0, 0);
        var speed = GustConstant / Math.Cbrt(front) * Math.Min(1, metres / RadiusMetres) * Falling(hours);
        return (speed * eastMetres / metres, speed * southMetres / metres);
    }
}

/// <summary>A chain of convective cells: a cell, and the daughters its gust fronts set off, as long as they find food.</summary>
public sealed record CellChain((int X, int Z, long Slot, int Index) Key, double BornHours, ConvectiveCell[] Cells)
{
    public double DiesHours => Cells.Max(cell => cell.EndHours);
}

public enum ConvectiveKind
{
    Shower,
    Thunderstorm,
    Squall
}

public static class ConvectiveWords
{
    public static string Of(ConvectiveKind kind) => kind.ToString().ToLowerInvariant();
}
