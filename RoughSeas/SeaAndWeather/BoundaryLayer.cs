using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The friction layer as a slab: f k×V + r V = −∇p/ρ, its friction r = C_D (u₁₀/V)² |V| / h from the ground's drag on the 10 m wind
/// (Holton and Hakim, the bulk boundary layer), so its slowing and turning follow from the drag and the latitude.
/// </summary>
public class BoundaryLayer(LowsConfig config, double depthMetres)
{
    public double FrictionPerSecond(double seaShare, double freeMps) => Rate(seaShare) * freeMps;

    public (double X, double Z) Slab(double pushX, double pushZ, double coriolis, double seaShare)
    {
        var push = Math.Sqrt(pushX * pushX + pushZ * pushZ);
        if (push <= 0) return (0, 0);
        var friction = FrictionPerSecond(seaShare, Speed(push, coriolis, seaShare));
        var scale = 1 / (friction * friction + coriolis * coriolis);
        return (scale * (friction * pushX - coriolis * pushZ), scale * (friction * pushZ + coriolis * pushX));
    }

    /// <summary>The layer's flow across the isobars, m²/s, for its slab wind: h r (r V + f k×V) / (r² + f²), the ground's stress over the planet's turning (Ekman) where the turning rules, and along the wind where friction does.</summary>
    public (double X, double Z) Transport(double windX, double windZ, double coriolis, double seaShare)
    {
        var friction = FrictionPerSecond(seaShare, Math.Sqrt(windX * windX + windZ * windZ));
        var held = friction * friction + coriolis * coriolis;
        if (held <= 0) return (0, 0);
        var scale = depthMetres * friction / held;
        return (scale * (friction * windX + coriolis * windZ), scale * (friction * windZ - coriolis * windX));
    }

    public double InflowRadians(double seaShare, double freeMps, double coriolis) => Math.Atan2(FrictionPerSecond(seaShare, freeMps), Math.Abs(coriolis));

    /// <summary>The share of a free wind that blows along the isobars at 10 m where the turning is <paramref name="coriolis"/>.</summary>
    public double AlongIsobars(double seaShare, double freeMps, double coriolis)
    {
        if (coriolis == 0) return 0;
        var friction = FrictionPerSecond(seaShare, Speed(Math.Abs(coriolis) * freeMps, coriolis, seaShare));
        return config.Surface.Ratio(seaShare) * coriolis * coriolis / (coriolis * coriolis + friction * friction);
    }

    private double Rate(double seaShare)
    {
        var ratio = config.Surface.Ratio(seaShare);
        return (seaShare * config.SeaDrag + (1 - seaShare) * config.LandDrag) * ratio * ratio / depthMetres;
    }

    private double Speed(double push, double coriolis, double seaShare)
    {
        var rate = Rate(seaShare);
        var turning = coriolis * coriolis;
        return Math.Sqrt((-turning + Math.Sqrt(turning * turning + 4 * rate * rate * push * push)) / (2 * rate * rate));
    }
}
