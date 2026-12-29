using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What lies over the lowest kilometre of air: drier air it draws in at its top, the faster where the winds at the ground
/// part and the air over it sinks, and the cold of space it radiates to. Air rising or sinking cools or warms the column.
/// </summary>
public class Sky(AirConfig config, Column column)
{
    private const double SecondsPerDay = 86400;

    /// <summary>The column's mean rising over that at its foot, which falls away evenly to nothing at its top.</summary>
    private const double MeanLift = 0.5;

    public void Meet(Air air, in AirStep step)
    {
        var lift = step.ConvergeMps + step.ClimbMps;
        air.Take(air.Humidity * (1 - Math.Exp(-(1 - config.FreeAirMoistureShare) * (config.EntrainmentMps + Math.Max(0, -lift)) * step.Seconds / config.BoundaryLayerMetres)));
        air.MoveAbove(-lift * MeanLift * step.Seconds * column.SinkingWarmsKelvinPerMetre);
        air.Radiate(config.RadiativeCoolingKelvinPerDay * step.Seconds / SecondsPerDay);
    }
}
