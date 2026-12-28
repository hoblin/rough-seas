using System;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// One cell of a shower or a thunderstorm, from its tower rising to its rain running out (Byers and Braham's three stages).
/// Positions are blocks, times game hours, sizes metres.
/// </summary>
/// <param name="VelocityX">How fast it moves, blocks an hour toward east.</param>
/// <param name="RainHours">When its rain reaches the ground and its downburst begins.</param>
/// <param name="CutHours">When its gust front has spread over the boundary-layer air it feeds on, and its updraft is cut off.</param>
/// <param name="EndHours">When the last of its rain reaches the ground.</param>
/// <param name="PeakMmPerHour">Its rain under its middle.</param>
/// <param name="GustConstant">A in the gust front's speed A R^(-1/3), m^(4/3)/s.</param>
/// <param name="GustDepthMetres">How deep its gust front is as it cuts the updraft off: how high it lifts the air ahead.</param>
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
    double FlashesPerMinute,
    double TopMetres,
    double StabilisesKelvin)
{
    private const double SecondsPerHour = 3600;

    public (double X, double Z) At(double hours) => (X + VelocityX * (hours - StartHours), Z + VelocityZ * (hours - StartHours));

    public bool IsAlive(double hours) => hours >= StartHours && hours < EndHours;

    /// <summary>The share of its rain, lightning and downburst that falls at a distance from its middle, a Gaussian over its own radius.</summary>
    public double Footprint(double metres) => Math.Exp(-metres * metres / (RadiusMetres * RadiusMetres));

    public double RainMmPerHour(double metres, double hours) => hours >= RainHours && hours < EndHours ? PeakMmPerHour * Footprint(metres) : 0;

    /// <summary>Ground strikes a square kilometre an hour.</summary>
    public double Flashes(double metres, double hours) =>
        hours >= RainHours && hours < CutHours ? FlashesPerMinute * 60 / (Math.PI * RadiusMetres * RadiusMetres / 1e6) * Footprint(metres) : 0;

    /// <summary>How far its gust front has spread from its middle: dR/dt = A R^(-1/3) from its own radius as the rain begins.</summary>
    public double GustFrontMetres(double hours)
    {
        if (hours < RainHours || hours >= EndHours || GustConstant <= 0) return 0;
        return Math.Pow(Math.Pow(RadiusMetres, 4.0 / 3) + 4.0 / 3 * GustConstant * (hours - RainHours) * SecondsPerHour, 0.75);
    }

    public double GustFrontMps(double hours) => GustFrontMetres(hours) is > 0 and var front ? GustConstant / Math.Cbrt(front) : 0;

    /// <summary>The fastest its outflow blows, as its gust front leaves its rain.</summary>
    public double StrongestGustMps => GustConstant > 0 ? GustConstant / Math.Cbrt(RadiusMetres) : 0;

    /// <summary>Its outflow at a place, m/s: radial, at the gust front's speed out to the front, slowing to nothing under its middle.</summary>
    public (double X, double Z) Outflow(double eastMetres, double southMetres, double hours)
    {
        var front = GustFrontMetres(hours);
        var metres = Math.Sqrt(eastMetres * eastMetres + southMetres * southMetres);
        if (front <= 0 || metres > front || metres <= 0) return (0, 0);
        var speed = GustConstant / Math.Cbrt(front) * Math.Min(1, metres / RadiusMetres);
        return (speed * eastMetres / metres, speed * southMetres / metres);
    }
}

/// <summary>A shower or a thunderstorm: a cell, and the daughters its gust fronts set off, as long as they find food.</summary>
public sealed record ConvectiveStorm((int X, int Z, long Slot) Key, double BornHours, ConvectiveCell[] Cells)
{
    public double DiesHours => Cells.Max(cell => cell.EndHours);

    public double StrongestGustMps => Cells.Max(cell => cell.StrongestGustMps);

    public double WettestMmPerHour => Cells.Max(cell => cell.PeakMmPerHour);

    public bool Thunders => Cells.Any(cell => cell.FlashesPerMinute > 0);

    /// <summary>The name a player knows it by, from what it grew into: a squall if its gust front rises the wind as a squall does (WMO), a thunderstorm if it strikes, else a shower.</summary>
    public string Name(ConvectionConfig config) => StrongestGustMps >= config.SquallRiseMps ? "squall" : Thunders ? "thunderstorm" : "shower";
}
