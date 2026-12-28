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
    private const int NodeBlocks = 512;
    private readonly Lattice nodes = new(NodeBlocks, 1, true, (x, z, hours) =>
    {
        var half = NodeBlocks / 2.0;
        var step = globe.Metres(2 * half) * airDensity;
        return [background(x, z, hours),
            -(background(x + half, z, hours) - background(x - half, z, hours)) / step,
            -(background(x, z + half, hours) - background(x, z - half, hours)) / step];
    });

    public double Pascals(double x, double z, double hours) => Smooth(x, z, hours).Pascals + lows.At(x, z, hours).Pascals;

    public PressureWind At(double x, double z, double hours)
    {
        var here = lows.At(x, z, hours);
        var smooth = Smooth(x, z, hours);
        var (windX, windZ) = Balanced(smooth.PushX, smooth.PushZ, z, seaShare(x, z));
        return new PressureWind(smooth.Pascals + here.Pascals, windX + here.WindX, windZ + here.WindZ, here.Presence, here.Storm, here.StormCode);
    }

    public void Forget() => nodes.Forget();

    public (double X, double Z) BoundaryLayer(double x, double z, double hours)
    {
        var wind = At(x, z, hours);
        var ratio = Ratio(seaShare(x, z));
        return (wind.X / ratio, wind.Z / ratio);
    }

    /// <summary>The boundary layer's flow across the isobars, m²/s: the ground's stress over the planet's turning, τ / (ρ f) (Ekman), turned by friction alone where the turning fades at the equator.</summary>
    public (double X, double Z) Transport(double x, double z, double hours)
    {
        var wind = At(x, z, hours);
        return Ekman(wind.X, wind.Z, z, seaShare(x, z));
    }

    public (double X, double Z) BackgroundTransport(double x, double z, double hours, double share, double stepBlocks)
    {
        var (windX, windZ) = CoarseBackground(x, z, hours, share, stepBlocks);
        return Ekman(windX, windZ, z, share);
    }

    /// <summary>The wind above the friction layer: the background's along the isobars and each low's and high's gradient wind.</summary>
    public (double X, double Z) Free(double x, double z, double hours)
    {
        var share = seaShare(x, z);
        var (windX, windZ) = CoarseFree(x, z, hours, share, NodeBlocks / 2.0);
        var (lowsX, lowsZ) = lows.FreeWind(x, z, hours);
        return (windX + lowsX, windZ + lowsZ);
    }

    public (double X, double Z) Background(double x, double z, double hours) => Background(x, z, hours, seaShare(x, z));

    public (double X, double Z) Background(double x, double z, double hours, double share)
    {
        var smooth = Smooth(x, z, hours);
        return Balanced(smooth.PushX, smooth.PushZ, z, share);
    }

    public (double X, double Z) CoarseBackground(double x, double z, double hours, double share, double stepBlocks)
    {
        var (pushX, pushZ) = CoarsePush(x, z, hours, stepBlocks);
        return Balanced(pushX, pushZ, z, share);
    }

    /// <summary>The background wind above the friction layer: the balanced wind less its part across the isobars, as fast as it would blow free of the ground.</summary>
    public (double X, double Z) CoarseFree(double x, double z, double hours, double share, double stepBlocks)
    {
        var (pushX, pushZ) = CoarsePush(x, z, hours, stepBlocks);
        var push = Math.Sqrt(pushX * pushX + pushZ * pushZ);
        if (push <= 0) return (0, 0);
        var (windX, windZ) = Balanced(pushX, pushZ, z, share);
        var across = (windX * pushX + windZ * pushZ) / push;
        var scale = 1 / (Ratio(share) * Math.Cos(Inflow(share)));
        return ((windX - across * pushX / push) * scale, (windZ - across * pushZ / push) * scale);
    }

    private (double X, double Z) CoarsePush(double x, double z, double hours, double stepBlocks)
    {
        var step = globe.Metres(2 * stepBlocks) * airDensity;
        return (-(background(x + stepBlocks, z, hours) - background(x - stepBlocks, z, hours)) / step,
            -(background(x, z + stepBlocks, hours) - background(x, z - stepBlocks, hours)) / step);
    }

    private (double Pascals, double PushX, double PushZ) Smooth(double x, double z, double hours)
    {
        var node = nodes.At(x, z, hours);
        return (node[0], node[1], node[2]);
    }

    private (double X, double Z) Balanced(double pushX, double pushZ, double z, double share)
    {
        var inflow = Inflow(share);
        var friction = 2 * Globe.RotationPerSecond * Math.Sin(ReferenceDegrees * GameMath.DEG2RAD_DOUBLE) * Math.Tan(inflow);
        var coriolis = globe.Coriolis(z);
        var scale = Ratio(share) / Math.Cos(inflow) / (friction * friction + coriolis * coriolis);
        return (scale * (friction * pushX - coriolis * pushZ), scale * (friction * pushZ + coriolis * pushX));
    }

    private (double X, double Z) Ekman(double windX, double windZ, double z, double share)
    {
        var drag = share * config.SeaDrag + (1 - share) * config.LandDrag;
        var friction = 2 * Globe.RotationPerSecond * Math.Sin(ReferenceDegrees * GameMath.DEG2RAD_DOUBLE) * Math.Tan(Inflow(share));
        var coriolis = globe.Coriolis(z);
        var turning = Math.Abs(coriolis) >= friction ? coriolis : (coriolis >= 0 ? friction : -friction);
        var scale = drag * Math.Sqrt(windX * windX + windZ * windZ) / turning;
        return (scale * windZ, -scale * windX);
    }

    private double Ratio(double share) => config.Surface.Ratio(share);

    private double Inflow(double share) => config.Surface.InflowRadians(share);
}
