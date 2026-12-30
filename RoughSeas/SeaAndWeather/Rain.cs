using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The rain out of one air, kg/m²: what its upper air condenses as it rises, and what storms draw out of it.
/// </summary>
public class Rain(AirConfig config)
{
    private const double SecondsPerHour = 3600;
    private const double SampleSeconds = 60;

    public double Fallen { get; private set; }

    public void Receive(double kilograms) => Fallen += kilograms;

    /// <summary>The large weather's rain where an air rises: what its upper air condenses over a short while. The air blended between its neighbours first gives up what it holds beyond saturation, which is no rain.</summary>
    public double MmPerHour(in AirState air, AirLevels levels, double convergeMps, double climbMps, double glideMps)
    {
        var upper = air.Upper(levels);
        var step = new AirStep(0, 0, 0, 0, 0, SampleSeconds, default, convergeMps, climbMps, glideMps);
        var theta = air.Lower().Theta(air.SurfacePascals);
        upper.Rise(step with { Seconds = 0 }, config.BoundaryLayerMetres, theta, air.Humidity);
        return upper.Rise(step, config.BoundaryLayerMetres, theta, air.Humidity) / SampleSeconds * SecondsPerHour;
    }
}
