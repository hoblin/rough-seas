using System;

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
/// <param name="ColdKelvin">How much colder than the surface air its outflow reaches the ground.</param>
/// <param name="StrikesPerMinute">The flashes that strike the ground a minute while it is mature.</param>
/// <param name="CloudKgPerSquareMetre">The water its cloud holds over a square metre: an adiabatic tower's, half what its rising air condenses from its base to its top.</param>
/// <param name="BaseMetres">Its cloud's base, where its rising air condenses.</param>
/// <param name="TopHours">When its rising air reaches its top.</param>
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
    double ColdKelvin,
    double StrikesPerMinute,
    double TopMetres,
    double CloudKgPerSquareMetre,
    double BaseMetres,
    double TopHours)
{
    private const double SecondsPerHour = 3600;
    private const double MinutesPerHour = 60;
    private const double SquareMetresPerSquareKm = 1e6;

    /// <summary>A front that slows as the cube root of its radius spreads so that its radius to this power grows evenly: dR/dt = A R^(-1/3).</summary>
    private const double SpreadPower = 4.0 / 3;

    /// <summary>How many of its radii out its rain and lightning are still counted.</summary>
    public const double FootprintRadii = 3;

    public (double X, double Z) At(double hours) => (X + VelocityX * (hours - StartHours), Z + VelocityZ * (hours - StartHours));

    /// <summary>Another like it, born somewhere else and at another moment.</summary>
    public ConvectiveCell BornAt(double x, double z, double hours)
    {
        var later = hours - StartHours;
        return this with { X = x, Z = z, StartHours = hours, TopHours = TopHours + later, RainHours = RainHours + later, CutHours = CutHours + later, EndHours = EndHours + later };
    }

    public bool IsAlive(double hours) => hours >= StartHours && hours < EndHours;

    /// <summary>
    /// How high its cloud's top stands: rising from its base at its birth to its top, as its air does, which speeds up as
    /// the root of its height, so that the height it has climbed grows as the square of the time.
    /// </summary>
    public double TowerMetres(double hours)
    {
        if (!IsAlive(hours)) return 0;
        var risen = Math.Clamp((hours - StartHours) / Math.Max(TopHours - StartHours, double.Epsilon), 0, 1);
        return BaseMetres + (TopMetres - BaseMetres) * risen * risen;
    }

    /// <summary>How hard it rains and strikes at a distance from its middle, against under it: a Gaussian over its own radius.</summary>
    public double Footprint(double metres) => Math.Exp(-metres * metres / (RadiusMetres * RadiusMetres));

    /// <summary>How much of its rain, and the downburst its rain drives, still falls: all of it while mature, dying away as it rains out (Byers and Braham's dissipating stage).</summary>
    public double Falling(double hours) =>
        hours < RainHours || hours >= EndHours ? 0 : hours < CutHours ? 1 : (EndHours - hours) / (EndHours - CutHours);

    public double RainMmPerHour(double metres, double hours) => PeakMmPerHour * Falling(hours) * Footprint(metres);

    /// <summary>Ground strikes a square kilometre an hour.</summary>
    public double StrikesAt(double metres, double hours) =>
        hours >= RainHours && hours < CutHours ? StrikesPerMinute * MinutesPerHour / (Math.PI * RadiusMetres * RadiusMetres / SquareMetresPerSquareKm) * Footprint(metres) : 0;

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
    public double Strikes => StrikesPerMinute * (CutHours - RainHours) * MinutesPerHour;

    public double FuelArea => Math.PI * FuelMetres * FuelMetres;

    /// <summary>The ground its rain counts for, m²: a Gaussian's over its radius.</summary>
    public double RainArea => Math.PI * RadiusMetres * RadiusMetres;

    /// <summary>All the water it rains, mm m².</summary>
    public double Water => PeakMmPerHour * RainArea * RainsFully;

    /// <summary>How many hours of its hardest rain its rain comes to.</summary>
    private double RainsFully => CutHours - RainHours + (EndHours - CutHours) / 2;

    /// <summary>It and another as one downpour: the ground and the water of both, for as long as either rained. It strikes as many times as the two did.</summary>
    public ConvectiveCell With(ConvectiveCell other)
    {
        var strikes = Strikes + other.Strikes;
        var starts = Math.Min(StartHours, other.StartHours);
        var (x, z) = At(starts);
        var one = this with
        {
            X = x,
            Z = z,
            StartHours = starts,
            RadiusMetres = Math.Sqrt(RadiusMetres * RadiusMetres + other.RadiusMetres * other.RadiusMetres),
            FuelMetres = Math.Sqrt(FuelMetres * FuelMetres + other.FuelMetres * other.FuelMetres),
            RainHours = Math.Min(RainHours, other.RainHours),
            CutHours = Math.Max(CutHours, other.CutHours),
            EndHours = Math.Max(EndHours, other.EndHours),
            // Both downbursts feed one gust front: the cube of its speed goes by the ground they fall on (Stull, eq. 15.14).
            GustConstant = Math.Cbrt(Cube(GustConstant) + Cube(other.GustConstant)),
            ColdKelvin = Math.Max(ColdKelvin, other.ColdKelvin),
            TopMetres = Math.Max(TopMetres, other.TopMetres),
            CloudKgPerSquareMetre = Math.Max(CloudKgPerSquareMetre, other.CloudKgPerSquareMetre),
            BaseMetres = Math.Min(BaseMetres, other.BaseMetres),
            TopHours = Math.Min(TopHours, other.TopHours)
        };
        return one with { PeakMmPerHour = (Water + other.Water) / (one.RainArea * one.RainsFully), StrikesPerMinute = strikes / ((one.CutHours - one.RainHours) * MinutesPerHour) };
    }

    private static double Cube(double value) => value * value * value;

    /// <summary>How far its outflow has spread by an hour, its cloud at least.</summary>
    public double SpreadMetres(double hours) => GustConstant > 0 && hours > RainHours ? FrontMetres(hours) : RadiusMetres;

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
