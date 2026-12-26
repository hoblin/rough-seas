using System;

namespace RoughSeas.SeaAndWeather;

public readonly record struct VortexShape(double BroadPascals, double BroadMetres, double TightPascals, double TightMetres, double Peakedness, bool Low)
{
    private const double BroadReach = 7;
    private const double TightReach = 20;

    public double ReachMetres => Math.Max(BroadPascals > 0 ? BroadReach * BroadMetres : 0, TightPascals > 0 ? TightReach * TightMetres : 0);

    public double Pascals(double metres)
    {
        var broad = metres < BroadReach * BroadMetres ? BroadPascals * Math.Exp(-metres / BroadMetres) : 0;
        var tight = TightPascals > 0 ? TightPascals * Core(metres) * Taper(metres) : 0;
        return Low ? -(broad + tight) : broad + tight;
    }

    public double PascalsPerMetre(double metres)
    {
        var broad = metres < BroadReach * BroadMetres ? BroadPascals / BroadMetres * Math.Exp(-metres / BroadMetres) : 0;
        var tight = TightPascals > 0 ? -TightPascals * (CoreSlope(metres) * Taper(metres) + Core(metres) * TaperSlope(metres)) : 0;
        return broad + tight;
    }

    public double GradientWind(double metres, double coriolis, double airDensity)
    {
        var turning = Math.Abs(coriolis) * metres / 2;
        var push = metres * PascalsPerMetre(metres) / airDensity;
        if (Low) return Math.Sqrt(turning * turning + push) - turning;
        var held = turning * turning - push;
        return held > 0 ? turning - Math.Sqrt(held) : turning;
    }

    private double Core(double metres) => metres <= 0 ? 1 : 1 - Math.Exp(-Math.Pow(TightMetres / metres, Peakedness));

    private double CoreSlope(double metres)
    {
        if (metres <= 0) return 0;
        var ratio = Math.Pow(TightMetres / metres, Peakedness);
        return -Peakedness * ratio / metres * Math.Exp(-ratio);
    }

    private double Taper(double metres)
    {
        var share = metres / (TightReach * TightMetres);
        return share >= 1 ? 0 : (1 - share * share) * (1 - share * share);
    }

    private double TaperSlope(double metres)
    {
        var reach = TightReach * TightMetres;
        var share = metres / reach;
        return share >= 1 ? 0 : -4 * share * (1 - share * share) / reach;
    }
}
