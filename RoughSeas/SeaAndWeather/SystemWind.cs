using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>The wind a low or a high blows at the surface: its gradient wind over the ground's ratio, the eyewall's where its warm core blows.</summary>
public class SystemWind(LowsConfig config, double airDensity)
{
    public double PeakMps(PressureSystem system, LowState state, double coriolis, double share)
    {
        var shape = system.Shape(state, airDensity);
        var peak = 0.0;
        foreach (var metres in new[] { system.TightMetres, system.BroadMetres * 0.5, system.BroadMetres, system.BroadMetres * 2 })
        {
            var gradient = shape.GradientWind(metres, coriolis, airDensity);
            peak = Math.Max(peak, SurfaceRatio(shape, metres, coriolis, gradient, share) * gradient);
        }
        return peak;
    }

    public double SurfaceRatio(VortexShape shape, double metres, double coriolis, double gradient, double share)
    {
        var ratio = config.Surface.Ratio(share);
        if (shape.TightPascals <= 0 || gradient <= 0) return ratio;
        var broad = (shape with { TightPascals = 0 }).GradientWind(metres, coriolis, airDensity);
        var core = Math.Clamp(1 - broad / gradient, 0, 1);
        return ratio + share * core * (config.WarmCore.EyewallRatio - config.Surface.SeaRatio);
    }

}
