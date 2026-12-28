using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>Where the wind that steers storms carries a place over some hours, forward or back in time, in blocks.</summary>
public class SteeringPath((double Hours, double X, double Z)[] points)
{
    public (double X, double Z) At(double hours)
    {
        var (first, last) = (points[0], points[^1]);
        var share = last.Hours == first.Hours ? 0 : Math.Clamp((hours - first.Hours) / (last.Hours - first.Hours), 0, 1) * (points.Length - 1);
        var below = Math.Min((int)share, points.Length - 2);
        if (below < 0) return (first.X, first.Z);
        var (from, to, t) = (points[below], points[below + 1], share - below);
        return (from.X + (to.X - from.X) * t, from.Z + (to.Z - from.Z) * t);
    }
}
