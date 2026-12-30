using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The rain out of one air: what the upper air condenses as it rises, what storms draw out of it, and what the lower air
/// holds beyond saturation, all in kg/m².
/// </summary>
public class Rain(AirConfig config, Column column)
{
    private const double SecondsPerHour = 3600;
    private const double SampleSeconds = 60;

    public double Fallen { get; private set; }

    public void Receive(double kilograms) => Fallen += kilograms;

    public void Meet(Air air, in AirStep step)
    {
        var lowerKg = air.Upper.Levels.Mass(0, air.Upper.FootMetres, air.Upper.AboveCelsius);
        var spills = air.Lower.Take(air.Lower.Humidity - Moisture.Saturation(air.Lower.WarmCelsius, config.SurfacePascals)) * lowerKg;
        Receive(spills);
        air.Upper.WarmAbove(column.KelvinOf(Moisture.LatentHeat * spills, config.SurfacePascals, air.Upper.AboveCelsius, tropics: 0), footShortKelvin: 0);
    }

    /// <summary>The large weather's rain where an air rises: what its upper air condenses over a short while, as its life's stretches do.</summary>
    public double MmPerHour(in AirState air, AirLevels levels, double convergeMps, double climbMps, double glideMps)
    {
        var upper = air.Upper(levels);
        var step = new AirStep(0, 0, 0, 0, 0, SampleSeconds, default, convergeMps, climbMps, glideMps);
        return upper.Rise(step, config.BoundaryLayerMetres, air.Humidity) / SampleSeconds * SecondsPerHour;
    }
}
