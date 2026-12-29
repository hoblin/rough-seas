using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The rain out of one air: it takes the water the air can no longer hold as it climbs a slope or glides up over colder
/// air, and what storms draw out of it. Where winds meet, the air that comes in brings as much as the air that rises takes.
/// </summary>
public class Rain(AirConfig config)
{
    private const double SecondsPerHour = 3600;

    /// <summary>All the water that has come to it, kg a kg of the air.</summary>
    public double Fallen { get; private set; }

    public void Receive(double humidity) => Fallen += humidity;

    public void Meet(Air air, in AirStep step)
    {
        var lift = AirState.Of(air).CloudShare(config) * Math.Max(0, step.ClimbMps + step.GlideMps);
        Receive(air.Take(air.Humidity * (1 - Math.Exp(-lift * step.Seconds / config.BoundaryLayerMetres))));
        Receive(air.Take(air.Humidity - Moisture.Saturation(air.WarmCelsius, config.SurfacePascals)));
        Receive(air.TakeFromAbove(air.HumidityAbove - config.VapourAbove * Moisture.Saturation(air.Celsius, config.SurfacePascals)));
    }

    /// <summary>The rain where an air rises, ρ w q, out of as much of it as is in cloud.</summary>
    public double MmPerHour(in AirState air, double risingMps) =>
        air.CloudShare(config) * config.AirDensity * Math.Max(0, risingMps) * air.Humidity * SecondsPerHour;
}
