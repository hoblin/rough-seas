using System;

namespace RoughSeas.SeaAndWeather;

public readonly record struct LowState(double X, double Z, double BroadPascals, double TightMps, double PeakMps);

/// <summary>
/// A low's or a high's whole life, worked out when its seed is brewed: positions in blocks, times in total game hours,
/// the broad part's depth in pascals and the warm core's wind in m/s.
/// </summary>
public abstract record PressureSystem
{
    public (int X, int Z, long Slot) Key { get; init; }
    public double BornHours { get; init; }
    public double StepHours { get; init; }
    public double BroadMetres { get; init; }
    public double TightMetres { get; init; }
    public HollandProfile Holland { get; init; } = new();
    public LowState[] Track { get; init; } = [];

    /// <summary>+1 where the pressure falls to the centre and the wind turns with the planet's spin, −1 where it rises and turns against it.</summary>
    public abstract double Sense { get; }

    public abstract string Kind { get; }

    public abstract bool HoldsAWarmCore { get; }

    /// <summary>The share of its growth still open to it at a broad depth, given what its contrast leaves.</summary>
    public virtual double Room(double contrastRoom, double broadPascals, double coriolis, double airDensity) => contrastRoom;

    public double DiesHours => BornHours + (Track.Length - 1) * StepHours;

    public bool IsAlive(double hours) => hours >= BornHours && hours <= DiesHours;

    public double GaleReachMetres => Math.Max(BroadMetres, 4 * TightMetres);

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

    public VortexShape Shape(LowState state, double airDensity)
    {
        var (tight, b) = Holland.Of(state.TightMps, airDensity);
        return new(state.BroadPascals, BroadMetres, tight, TightMetres, b, Sense);
    }

    public double TightPascals(double mps, double airDensity) => Holland.Of(mps, airDensity).Pascals;

    public virtual bool Equals(PressureSystem? other) => other != null && EqualityContract == other.EqualityContract && Key == other.Key && BornHours == other.BornHours;

    public override int GetHashCode() => HashCode.Combine(EqualityContract, Key, BornHours);
}

public sealed record Low : PressureSystem
{
    public override double Sense => 1;

    public override string Kind => "low";

    public override bool HoldsAWarmCore => true;
}

public sealed record High : PressureSystem
{
    public override double Sense => -1;

    public override string Kind => "high";

    public override bool HoldsAWarmCore => false;

    /// <summary>Gradient balance holds round a high only while its push stays under ρ f² r / 4, here at its e-folding.</summary>
    public override double Room(double contrastRoom, double broadPascals, double coriolis, double airDensity) =>
        Math.Min(contrastRoom, Math.Max(0, 1 - broadPascals / (airDensity * coriolis * coriolis * BroadMetres * BroadMetres * Math.E / 4)));
}
