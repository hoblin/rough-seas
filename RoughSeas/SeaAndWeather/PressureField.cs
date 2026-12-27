using System;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public readonly record struct PressureWind(double Pascals, double X, double Z, double Presence, Low? Storm, string? StormCode)
{
    public double Speed => Math.Sqrt(X * X + Z * Z);
}

public class PressureField(LowsConfig config, Globe globe, Lows lows, Func<double, double, double, double> background, Func<double, double, double> seaShare,
    double airDensity)
{
    private const double ReferenceDegrees = 45;
    private const double GradientStepBlocks = 64;

    public double Pascals(double x, double z, double hours) => background(x, z, hours) + lows.At(x, z, hours).Pascals;

    public PressureWind At(double x, double z, double hours)
    {
        var here = lows.At(x, z, hours);
        var (windX, windZ) = Background(x, z, hours);
        return new PressureWind(background(x, z, hours) + here.Pascals, windX + here.WindX, windZ + here.WindZ, here.Presence, here.Storm, here.StormCode);
    }

    public (double X, double Z) BoundaryLayer(double x, double z, double hours)
    {
        var wind = At(x, z, hours);
        var ratio = Ratio(seaShare(x, z));
        return (wind.X / ratio, wind.Z / ratio);
    }

    public (double X, double Z) Background(double x, double z, double hours) => Background(x, z, hours, seaShare(x, z));

    public (double X, double Z) Background(double x, double z, double hours, double share)
    {
        var step = globe.Metres(2 * GradientStepBlocks) * airDensity;
        var pushX = -(background(x + GradientStepBlocks, z, hours) - background(x - GradientStepBlocks, z, hours)) / step;
        var pushZ = -(background(x, z + GradientStepBlocks, hours) - background(x, z - GradientStepBlocks, hours)) / step;
        var inflow = Inflow(share);
        var friction = 2 * Globe.RotationPerSecond * Math.Sin(ReferenceDegrees * GameMath.DEG2RAD_DOUBLE) * Math.Tan(inflow);
        var coriolis = globe.Coriolis(z);
        var scale = Ratio(share) / Math.Cos(inflow) / (friction * friction + coriolis * coriolis);
        return (scale * (friction * pushX - coriolis * pushZ), scale * (friction * pushZ + coriolis * pushX));
    }

    private double Ratio(double share) => share * config.Surface.SeaRatio + (1 - share) * config.Surface.LandRatio;

    private double Inflow(double share) => (share * config.Surface.SeaInflowDegrees + (1 - share) * config.Surface.LandInflowDegrees) * GameMath.DEG2RAD_DOUBLE;
}
