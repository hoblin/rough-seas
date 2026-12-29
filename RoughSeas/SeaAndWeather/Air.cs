using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The lowest kilometre of air over a place, and the one keeper of its heat and water: whatever warms, dries or moistens
/// it does so through here, and what is taken from it is handed back as an amount, to go on somewhere else.
/// </summary>
/// <param name="celsius">Its temperature where its life begins, and so the column's over it.</param>
/// <param name="humidity">Its vapour there, kg/kg.</param>
/// <param name="humidityAbove">The vapour the column over it holds there.</param>
public class Air(double celsius, double humidity, double humidityAbove)
{
    /// <summary>The temperature its travels have given it, without the day's warmth.</summary>
    public double Celsius { get; private set; } = celsius;

    /// <summary>The warmth the day's thermals have mixed through it, K.</summary>
    public double DayKelvin { get; private set; }

    /// <summary>Specific humidity, kg/kg.</summary>
    public double Humidity { get; private set; } = humidity;

    /// <summary>All the vapour of the column over it, kg for each kg of this air.</summary>
    public double HumidityAbove { get; private set; } = humidityAbove;

    /// <summary>The temperature at the ground the column over it stands on. The column learns of the warmth below it only from what rises into it.</summary>
    public double AboveCelsius { get; private set; } = celsius;

    /// <summary>How much warmer the column is than its foot would have it, K, its mean, growing with height: what storms have warmed it by, less what sinking has warmed its foot by more.</summary>
    public double AloftKelvin { get; private set; }

    /// <summary>How far it has been lifted and not yet sunk back, m.</summary>
    public double LiftedMetres { get; private set; }

    public double WarmCelsius => Celsius + DayKelvin;

    /// <summary>Gives up a share of itself for air of another warmth and moisture, as over the sea.</summary>
    public void MixWith(double celsius, double humidity, double share)
    {
        Celsius += (celsius - Celsius) * share;
        DayKelvin *= 1 - share;
        LiftedMetres *= 1 - share;
        Humidity += (humidity - Humidity) * share;
    }

    /// <summary>Takes on the temperature of the country it crosses by a share.</summary>
    public void Follow(double celsius, double share) => Celsius += (celsius - Celsius) * share;

    /// <summary>Thermals mix the ground's warmth of the day through it; ground colder than it leaves it as it is.</summary>
    public void Stir(double groundKelvin, double share) => DayKelvin += Math.Max(0, groundKelvin - DayKelvin) * share;

    /// <summary>
    /// Loses heat to space: the day's warmth, and out of the column over it first the lid sinking has put on it, then what
    /// its foot holds over where it rests, then what storms have warmed it by aloft.
    /// </summary>
    /// <param name="restsKelvin">How much colder than this air's own temperature the column's foot comes to rest.</param>
    public void Radiate(double kelvin, double restsKelvin)
    {
        DayKelvin = Math.Max(0, DayKelvin - kelvin);
        var over = Math.Max(0, AboveCelsius - (Celsius - restsKelvin));
        var lid = Math.Min(Math.Min(over, kelvin / Column.MeanOfFoot), Math.Max(0, -AloftKelvin) / Column.MeanOfTop);
        MoveAbove(-lid);
        var foot = Math.Min(over - lid, kelvin - lid * Column.MeanOfFoot);
        AboveCelsius -= foot;
        if (AloftKelvin > 0) AloftKelvin = Math.Max(0, AloftKelvin - (kelvin - lid * Column.MeanOfFoot - foot));
    }

    /// <summary>The heat of rain warms the column over it: first its foot, by as much as that is colder than what rises into it, then all the way up.</summary>
    public void WarmAbove(double kelvin, double footShortKelvin)
    {
        var foot = Math.Clamp(footShortKelvin, 0, kelvin);
        AboveCelsius += foot;
        AloftKelvin += kelvin - foot;
    }

    /// <summary>The column sinks and warms, or rises and cools: most at its foot, and not at all at its top.</summary>
    public void MoveAbove(double footKelvin)
    {
        AboveCelsius += footKelvin;
        AloftKelvin -= footKelvin * Column.MeanOfTop;
    }

    /// <summary>Rises by so much, or sinks back.</summary>
    public void Lift(double metres) => LiftedMetres = Math.Max(0, LiftedMetres + metres);

    public void Moisten(double humidity) => Humidity += humidity;

    /// <summary>Mixes vapour up into the column over it, or down out of it where that is negative.</summary>
    public void MixUp(double humidity)
    {
        var moved = Math.Clamp(humidity, -HumidityAbove, Humidity);
        Humidity -= moved;
        HumidityAbove += moved;
    }

    /// <summary>Spreads out at the ground by a share and draws the column over it down in its place, with the vapour that brings.</summary>
    public void SpreadUnder(double share, double comesDown)
    {
        var down = Math.Min(comesDown, HumidityAbove);
        Humidity += down - Humidity * share;
        HumidityAbove -= down;
    }

    /// <summary>The column over it sinks by a share of its vapour's depth: the drier air above comes down in its place, and the vapour it held flows out sideways below.</summary>
    public void SinkAbove(double share) => HumidityAbove *= 1 - share;

    /// <summary>More of the same air flows in and carries its vapour up into the column.</summary>
    public void Gather(double humidity) => HumidityAbove += humidity;

    /// <summary>Gives up vapour out of all it and the column over it hold, of each by its share, and says how much.</summary>
    public double TakeFromAll(double humidity)
    {
        var held = Humidity + HumidityAbove;
        if (held <= 0) return 0;
        var share = Math.Clamp(humidity / held, 0, 1);
        (Humidity, HumidityAbove) = (Humidity * (1 - share), HumidityAbove * (1 - share));
        return held * share;
    }

    public double TakeFromAbove(double humidity)
    {
        var taken = Math.Clamp(humidity, 0, HumidityAbove);
        HumidityAbove -= taken;
        return taken;
    }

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
