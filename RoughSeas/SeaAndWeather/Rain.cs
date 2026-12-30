using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The rain out of one air, kg/m²: what of its upper air's cloud water grows to rain, and what storms draw out of it.
/// </summary>
public class Rain(AirConfig config)
{
    private const double SecondsPerHour = 3600;

    public double Fallen { get; private set; }

    public void Receive(double kilograms) => Fallen += kilograms;

    /// <summary>The large weather's rain here now: how fast the cloud water of its upper air grows to rain.</summary>
    public double MmPerHour(in AirState air, AirLevels levels, double seaShare) => air.Upper(levels).RainingPerSecond(seaShare) * SecondsPerHour;
}
