using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The lowest kilometre of air over a place, and the one keeper of its heat and water: whatever warms, dries or moistens
/// it does so through here, and what is taken from it is handed back as an amount, to go on somewhere else.
/// </summary>
/// <param name="celsius">Its temperature where its life begins, and so the column's over it.</param>
/// <param name="humidity">Its vapour there, kg/kg.</param>
public class Air(double celsius, double humidity)
{
    /// <summary>The temperature its travels have given it, without the day's warmth.</summary>
    public double Celsius { get; private set; } = celsius;

    /// <summary>The warmth the day's thermals have mixed through it, K.</summary>
    public double DayKelvin { get; private set; }

    /// <summary>Specific humidity, kg/kg.</summary>
    public double Humidity { get; private set; } = humidity;

    /// <summary>The temperature at the ground the column over it stands on. The column learns of the warmth below it only from what rises into it.</summary>
    public double AboveCelsius { get; private set; } = celsius;

    /// <summary>What storms and the column's own rising and sinking have warmed it by, K, the more the higher.</summary>
    public double AloftKelvin { get; private set; }

    /// <summary>How far it has been lifted and not yet sunk back, m.</summary>
    public double LiftedMetres { get; private set; }

    public double WarmCelsius => Celsius + DayKelvin;

    /// <summary>Gives up a share of itself for air of another warmth and moisture, as over the sea.</summary>
    public void MixWith(double celsius, double humidity, double share)
    {
        Celsius += (celsius - Celsius) * share;
        DayKelvin *= 1 - share;
        Humidity += (humidity - Humidity) * share;
    }

    /// <summary>Takes on the temperature of the country it crosses by a share.</summary>
    public void Follow(double celsius, double share) => Celsius += (celsius - Celsius) * share;

    /// <summary>Thermals mix the ground's warmth of the day through it; ground colder than it leaves it as it is.</summary>
    public void Stir(double groundKelvin, double share) => DayKelvin += Math.Max(0, groundKelvin - DayKelvin) * share;

    /// <summary>Loses heat to space: the day's warmth, and what the column over it holds beyond its own.</summary>
    public void Radiate(double kelvin)
    {
        DayKelvin = Math.Max(0, DayKelvin - kelvin);
        var under = Math.Clamp(AboveCelsius - Celsius, 0, kelvin);
        AboveCelsius -= under;
        if (AloftKelvin > 0) AloftKelvin = Math.Max(0, AloftKelvin - (kelvin - under));
    }

    /// <summary>The heat of rain warms the column over it: first where it is colder than this air, then all the way up.</summary>
    public void WarmAbove(double kelvin)
    {
        var under = Math.Clamp(Celsius - AboveCelsius, 0, kelvin);
        AboveCelsius += under;
        AloftKelvin += kelvin - under;
    }

    /// <summary>The column sinks, and warms, or rises, and cools.</summary>
    public void MoveAbove(double warmsKelvin) => AloftKelvin += warmsKelvin;

    /// <summary>Rises by so much, or sinks back.</summary>
    public void Lift(double metres) => LiftedMetres = Math.Max(0, LiftedMetres + metres);

    public void Moisten(double humidity) => Humidity += humidity;

    /// <summary>Gives up vapour, no more than it holds, and says how much.</summary>
    public double Take(double humidity)
    {
        var taken = Math.Clamp(humidity, 0, Humidity);
        Humidity -= taken;
        return taken;
    }
}

/// <summary>A stretch of an air's way: where and when its middle is, the wind that carries it there, and what lifts it.</summary>
/// <param name="ConvergeMps">How fast it rises where winds meet, or sinks where they part, m/s.</param>
/// <param name="ClimbMps">How fast the slope under it lifts it.</param>
/// <param name="GlideMps">How fast a passing low lifts it over colder air.</param>
public readonly record struct AirStep(double X, double Z, double Hours, double WindX, double WindZ, double Seconds, Surface Under, double ConvergeMps, double ClimbMps, double GlideMps)
{
    public double Mps => Math.Sqrt(WindX * WindX + WindZ * WindZ);

    public double RisingMps => ConvergeMps + ClimbMps + GlideMps;
}
