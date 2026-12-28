using System;
using System.Collections.Concurrent;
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
    private const int CacheLimit = 262144;

    private readonly ConcurrentDictionary<(int X, int Z, long Hour), (double Pascals, double PushX, double PushZ)> nodes = new(Environment.ProcessorCount, 0);
    private int added;

    public double Pascals(double x, double z, double hours) => Smooth(x, z, hours).Pascals + lows.At(x, z, hours).Pascals;

    public PressureWind At(double x, double z, double hours)
    {
        var here = lows.At(x, z, hours);
        var smooth = Smooth(x, z, hours);
        var (windX, windZ) = Balanced(smooth.PushX, smooth.PushZ, z, seaShare(x, z));
        return new PressureWind(smooth.Pascals + here.Pascals, windX + here.WindX, windZ + here.WindZ, here.Presence, here.Storm, here.StormCode);
    }

    public void Forget()
    {
        added = 0;
        nodes.Clear();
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
        var smooth = Smooth(x, z, hours);
        return Balanced(smooth.PushX, smooth.PushZ, z, share);
    }

    public (double X, double Z) CoarseBackground(double x, double z, double hours, double share, double stepBlocks)
    {
        var step = globe.Metres(2 * stepBlocks) * airDensity;
        var pushX = -(background(x + stepBlocks, z, hours) - background(x - stepBlocks, z, hours)) / step;
        var pushZ = -(background(x, z + stepBlocks, hours) - background(x, z - stepBlocks, hours)) / step;
        return Balanced(pushX, pushZ, z, share);
    }

    private (double Pascals, double PushX, double PushZ) Smooth(double x, double z, double hours)
    {
        var at = hours;
        var hour = (long)Math.Floor(at);
        var later = at - hour;
        var (gridX, gridZ) = (x / NodeBlocks - 0.5, z / NodeBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(gridX), (int)Math.Floor(gridZ));
        var (east, south) = (gridX - westX, gridZ - northZ);
        double pascals = 0, pushX = 0, pushZ = 0;
        for (var dt = 0; dt <= 1; dt++)
        for (var dz = 0; dz <= 1; dz++)
        for (var dx = 0; dx <= 1; dx++)
        {
            var weight = (dt == 0 ? 1 - later : later) * (dz == 0 ? 1 - south : south) * (dx == 0 ? 1 - east : east);
            if (weight == 0) continue;
            var node = Node(westX + dx, northZ + dz, hour + dt);
            pascals += weight * node.Pascals;
            pushX += weight * node.PushX;
            pushZ += weight * node.PushZ;
        }
        return (pascals, pushX, pushZ);
    }

    private (double Pascals, double PushX, double PushZ) Node(int nodeX, int nodeZ, long hour)
    {
        if (nodes.TryGetValue((nodeX, nodeZ, hour), out var node)) return node;
        if (System.Threading.Interlocked.Increment(ref added) > CacheLimit)
        {
            added = 0;
            nodes.Clear();
        }
        return nodes.GetOrAdd((nodeX, nodeZ, hour), static (key, field) => field.Read(key.X, key.Z, key.Hour), this);
    }

    private (double Pascals, double PushX, double PushZ) Read(int nodeX, int nodeZ, long hour)
    {
        var (x, z) = ((nodeX + 0.5) * NodeBlocks, (nodeZ + 0.5) * NodeBlocks);
        var half = NodeBlocks / 2.0;
        var step = globe.Metres(2 * half) * airDensity;
        return (background(x, z, hour),
            -(background(x + half, z, hour) - background(x - half, z, hour)) / step,
            -(background(x, z + half, hour) - background(x, z - half, hour)) / step);
    }

    private (double X, double Z) Balanced(double pushX, double pushZ, double z, double share)
    {
        var inflow = Inflow(share);
        var friction = 2 * Globe.RotationPerSecond * Math.Sin(ReferenceDegrees * GameMath.DEG2RAD_DOUBLE) * Math.Tan(inflow);
        var coriolis = globe.Coriolis(z);
        var scale = Ratio(share) / Math.Cos(inflow) / (friction * friction + coriolis * coriolis);
        return (scale * (friction * pushX - coriolis * pushZ), scale * (friction * pushZ + coriolis * pushX));
    }

    private double Ratio(double share) => share * config.Surface.SeaRatio + (1 - share) * config.Surface.LandRatio;

    private double Inflow(double share) => (share * config.Surface.SeaInflowDegrees + (1 - share) * config.Surface.LandInflowDegrees) * GameMath.DEG2RAD_DOUBLE;
}
