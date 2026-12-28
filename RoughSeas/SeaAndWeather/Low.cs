using System;

namespace RoughSeas.SeaAndWeather;

public readonly record struct LowState(double X, double Z, double BroadPascals, double TightMps, double PeakMps);

/// <summary>
/// A low's or a high's whole life, worked out when its seed is brewed: positions in blocks, times in total game hours,
/// the broad part's depth in pascals and the warm core's wind in m/s.
/// </summary>
public sealed record Low
{
    private const double E = Math.E;

    public required (int X, int Z, long Slot) Key { get; init; }
    public required bool IsLow { get; init; }
    public required double BornHours { get; init; }
    public required double StepHours { get; init; }
    public required double BroadMetres { get; init; }
    public required double TightMetres { get; init; }
    public required double Peakedness { get; init; }
    public required LowState[] Track { get; init; }

    public double DiesHours => BornHours + (Track.Length - 1) * StepHours;

    public bool IsAlive(double hours) => hours >= BornHours && hours <= DiesHours;

    public double WindiestMetres => Math.Max(BroadMetres, 4 * TightMetres);

    public (double X, double Z) CentreAt(double hours)
    {
        var state = StateAt(hours);
        return (state.X, state.Z);
    }

    public LowState StateAt(double hours)
    {
        var at = Math.Clamp((hours - BornHours) / StepHours, 0, Track.Length - 1);
        var step = Math.Min((int)Math.Floor(at), Track.Length - 2);
        if (step < 0) return Track[0];
        var (from, to, t) = (Track[step], Track[step + 1], at - step);
        return new LowState(from.X + (to.X - from.X) * t, from.Z + (to.Z - from.Z) * t, from.BroadPascals + (to.BroadPascals - from.BroadPascals) * t,
            from.TightMps + (to.TightMps - from.TightMps) * t, from.PeakMps + (to.PeakMps - from.PeakMps) * t);
    }

    public VortexShape ShapeAt(double hours, double airDensity) => Shape(StateAt(hours), airDensity);

    public VortexShape Shape(LowState state, double airDensity) =>
        new(state.BroadPascals, BroadMetres, TightPascals(state.TightMps, airDensity), TightMetres, Peakedness, IsLow);

    public double TightPascals(double mps, double airDensity) => airDensity * E * mps * mps / Peakedness;

    public bool Equals(Low? other) => other != null && Key == other.Key && IsLow == other.IsLow && BornHours == other.BornHours;

    public override int GetHashCode() => HashCode.Combine(Key, IsLow, BornHours);
}
