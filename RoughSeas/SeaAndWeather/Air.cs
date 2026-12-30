using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>The air over a place in its two layers: the lower air that brings water from the ground and the sea up to its cloud base, and the upper air over it that stores it, where clouds form.</summary>
public sealed class Air(LowerAir lower, UpperAir upper)
{
    public LowerAir Lower { get; } = lower;

    public UpperAir Upper { get; } = upper;

    /// <summary>Gives up so much vapour, kg/m², out of both layers by what each holds, and says how much it could.</summary>
    public double TakeFromAll(double kilograms, double surfacePascals)
    {
        var lowerHolds = Lower.Humidity * Upper.Levels.Mass(0, Upper.FootMetres, Upper.AboveCelsius);
        var held = lowerHolds + Upper.Vapour;
        if (held <= 0) return 0;
        var share = Math.Clamp(kilograms / held, 0, 1);
        Lower.Dry(share);
        Upper.Dry(share);
        return held * share;
    }
}

/// <summary>
/// The air under the clouds, mixed from the ground to its own cloud base, so it holds no cloud of itself: it takes warmth
/// and water from the sea and the ground and hands its water up to the upper air.
/// </summary>
public sealed class LowerAir(double celsius, double humidity, double dayKelvin = 0)
{
    /// <summary>The temperature its travels have given it, without the day's warmth.</summary>
    public double Celsius { get; private set; } = celsius;

    /// <summary>The warmth the day's thermals have mixed through it, K.</summary>
    public double DayKelvin { get; private set; } = dayKelvin;

    /// <summary>Specific humidity, kg/kg.</summary>
    public double Humidity { get; private set; } = humidity;

    public double WarmCelsius => Celsius + DayKelvin;

    /// <summary>How deep it stands: up to where its air, lifted, condenses, and no higher than the top of the upper air.</summary>
    public double Metres(double surfacePascals, double topMetres) => Math.Min(topMetres, Moisture.CloudBaseMetres(WarmCelsius, Humidity, surfacePascals));

    public void MixWith(double celsius, double humidity, double share)
    {
        Celsius += (celsius - Celsius) * share;
        DayKelvin *= 1 - share;
        Humidity += (humidity - Humidity) * share;
    }

    public void Follow(double celsius, double share) => Celsius += (celsius - Celsius) * share;

    public void Stir(double groundKelvin, double share) => DayKelvin += Math.Max(0, groundKelvin - DayKelvin) * share;

    public void Radiate(double kelvin) => DayKelvin = Math.Max(0, DayKelvin - kelvin);

    public void Moisten(double humidity) => Humidity += humidity;

    public void Dry(double share) => Humidity *= 1 - share;

    public double Take(double humidity)
    {
        var taken = Math.Clamp(humidity, 0, Humidity);
        Humidity -= taken;
        return taken;
    }

    /// <summary>Takes its side of what crosses its cloud base: the air of a band it has grown into, what entrainment carries off, and the upper air sinking into it while it spreads out at the ground.</summary>
    public void Receive(in Crossing crossing)
    {
        if (crossing.LowerKg <= 0) return;
        if (crossing.BandKg > 0) Humidity = (Humidity * (crossing.LowerKg - crossing.BandKg) + crossing.BandVapour) / crossing.LowerKg;
        Humidity = Math.Max(0, Humidity - crossing.EntrainedVapour / crossing.LowerKg);
        Humidity += (crossing.SinkingHumidity - Humidity) * crossing.SinkingShare;
    }
}

/// <summary>A stretch of an air's way: where and when its middle is, the wind that carries it there, and what lifts it.</summary>
/// <param name="ConvergeMps">How fast it rises where winds meet, or sinks where they part, m/s, at the top of the friction layer.</param>
/// <param name="ClimbMps">How fast the slope under it lifts it.</param>
/// <param name="GlideMps">How fast a passing low lifts it over colder air.</param>
public readonly record struct AirStep(double X, double Z, double Hours, double WindX, double WindZ, double Seconds, Surface Under, double ConvergeMps, double ClimbMps, double GlideMps)
{
    public double Mps => Math.Sqrt(WindX * WindX + WindZ * WindZ);

    public double RisingMps => ConvergeMps + ClimbMps + GlideMps;

    /// <summary>How fast it rises at a height: where winds meet, as fast as the friction layer's flow converges below that height, then all of it; the slope and the glide lift it whole.</summary>
    public double MpsAt(double metres, double frictionMetres) => ConvergeMps * Math.Min(1, metres / frictionMetres) + ClimbMps + GlideMps;
}
