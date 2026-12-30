using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>The heights the upper air holds its vapour at: levels of a fixed depth from the ground to the standard tropopause, weighed by the column's own pressure.</summary>
public sealed class AirLevels(Column column, double surfacePascals, double levelMetres, double topMetres)
{
    public int Count { get; } = (int)Math.Ceiling(topMetres / levelMetres);

    public double TopMetres => topMetres;

    public double SurfacePascals => surfacePascals;

    public Column Column => column;

    public double Bottom(int level) => level * levelMetres;

    public double Top(int level) => Math.Min(topMetres, (level + 1) * levelMetres);

    public int Containing(double metres) => Math.Clamp((int)(metres / levelMetres), 0, Count - 1);

    public double Pascals(double metres, double columnCelsius) => column.Pascals(surfacePascals, columnCelsius, metres);

    /// <summary>The air between two heights, kg/m².</summary>
    public double Mass(double from, double to, double columnCelsius) =>
        to > from ? (Pascals(from, columnCelsius) - Pascals(to, columnCelsius)) / Moisture.Gravity : 0;

    public double Density(double metres, double columnCelsius, double aloftKelvin) =>
        Pascals(metres, columnCelsius) / (Moisture.DryGasConstant * (Moisture.Kelvin + column.CelsiusAt(metres, columnCelsius, aloftKelvin, 0)));

    /// <summary>
    /// The share of the speed it rises at over the friction layer that air rises at a height: all of it in the friction
    /// layer, and over it what continuity leaves, the rising air flowing out sideways evenly by pressure up to the
    /// tropopause, where nothing rises: ρ w falls as p − p_top.
    /// </summary>
    public double RisingShare(double metres, double frictionMetres, double columnCelsius, double aloftKelvin)
    {
        if (metres <= frictionMetres) return 1;
        if (metres >= topMetres) return 0;
        var (friction, top) = (Pascals(frictionMetres, columnCelsius), Pascals(topMetres, columnCelsius));
        return Density(frictionMetres, columnCelsius, aloftKelvin) / Density(metres, columnCelsius, aloftKelvin) * (Pascals(metres, columnCelsius) - top) / (friction - top);
    }
}

/// <summary>
/// The air from the lower air's cloud base to the tropopause: the column's temperature, and its vapour at each level, the
/// levels over its foot its own. Its water stays where it was brought: it climbs only with rising air, at its speed, and
/// sinking air carries it back down and out sideways. A level comes to cloud where its water nears saturation.
/// </summary>
public sealed class UpperAir
{
    private const double ShapeTop = 0.02;

    private readonly double[] humidity;

    public UpperAir(AirLevels levels, double aboveCelsius, double aloftKelvin, double footMetres, double[] humidity)
    {
        Levels = levels;
        AboveCelsius = aboveCelsius;
        AloftKelvin = aloftKelvin;
        FootMetres = footMetres;
        this.humidity = humidity;
    }

    /// <summary>A new air's, at the share of saturation of the air under it, falling with pressure as (p / p_s − 0.02) / 0.98, Manabe and Wetherald's (1967) relative humidity from Möller's climatology.</summary>
    public static UpperAir Start(AirLevels levels, double celsius, double relativeHumidity, double footMetres)
    {
        var air = new UpperAir(levels, celsius, 0, footMetres, new double[levels.Count]);
        for (var level = 0; level < levels.Count; level++)
        {
            var middle = (levels.Bottom(level) + levels.Top(level)) / 2;
            var shape = Math.Max(0, (air.PascalsAt(middle) / levels.SurfacePascals - ShapeTop) / (1 - ShapeTop));
            air.humidity[level] = Math.Min(1, relativeHumidity * shape) * air.SaturationAt(middle);
        }
        return air;
    }

    public AirLevels Levels { get; }

    /// <summary>The temperature at the ground the column stands on. The column learns of the warmth below it only from what rises into it.</summary>
    public double AboveCelsius { get; private set; }

    /// <summary>How much warmer the column is than its foot would have it, K, its mean, growing with height: what storms have warmed it by, less what sinking has warmed its foot by more.</summary>
    public double AloftKelvin { get; private set; }

    /// <summary>Where it begins: the lower air's cloud base as the two last met.</summary>
    public double FootMetres { get; private set; }

    public ReadOnlySpan<double> Humidities => humidity;

    public double CelsiusAt(double metres) => Levels.Column.CelsiusAt(metres, AboveCelsius, AloftKelvin, 0);

    public double PascalsAt(double metres) => Levels.Pascals(metres, AboveCelsius);

    public double SaturationAt(double metres) => Moisture.Saturation(CelsiusAt(metres), PascalsAt(metres));

    /// <summary>The most vapour it holds at a height: saturation over water above freezing and over ice below, where cloud ice grows on the vapour and falls (Bergeron and Findeisen).</summary>
    public double HoldsAt(double metres) => Moisture.CloudSaturation(CelsiusAt(metres), PascalsAt(metres));

    public double OwnBottom(int level) => Math.Max(Levels.Bottom(level), FootMetres);

    public double OwnMiddle(int level) => (OwnBottom(level) + Levels.Top(level)) / 2;

    public double OwnMass(int level) => Levels.Mass(OwnBottom(level), Levels.Top(level), AboveCelsius);

    public int FootLevel => Levels.Containing(FootMetres);

    public bool Owns(int level) => Levels.Top(level) > FootMetres;

    public double HumidityAt(int level) => humidity[level];

    public double FootHumidity => humidity[FootLevel];

    /// <summary>All its vapour, kg/m².</summary>
    public double Vapour
    {
        get
        {
            var vapour = 0.0;
            for (var level = FootLevel; level < Levels.Count; level++)
                if (Owns(level)) vapour += humidity[level] * OwnMass(level);
            return vapour;
        }
    }

    /// <summary>The air between two heights and the vapour it holds, kg/m².</summary>
    public (double Kg, double Vapour) Band(double from, double to)
    {
        var (kg, vapour) = (0.0, 0.0);
        for (var level = Levels.Containing(from); level < Levels.Count && Levels.Bottom(level) < to; level++)
        {
            var mass = Levels.Mass(Math.Max(from, Levels.Bottom(level)), Math.Min(to, Levels.Top(level)), AboveCelsius);
            kg += mass;
            vapour += mass * humidity[level];
        }
        return (kg, vapour);
    }

    public void Dry(double share)
    {
        for (var level = 0; level < humidity.Length; level++) humidity[level] *= 1 - share;
    }

    /// <summary>Takes its side of what crosses its foot, then rises or sinks over a stretch; says how much water, kg/m², it could no longer hold.</summary>
    public double Receive(in Crossing crossing, in AirStep step, double frictionMetres)
    {
        MoveFoot(crossing.FootMetres, crossing.InflowHumidity);
        var footMass = OwnMass(FootLevel);
        if (footMass > 0) humidity[FootLevel] = Math.Max(0, humidity[FootLevel] + crossing.EntrainedVapour / footMass);
        return Rise(step, frictionMetres, crossing.InflowHumidity);
    }

    /// <summary>
    /// Each level takes the air that rising or sinking brings to it from where it stood a stretch before, the lower air's
    /// where that lies under its foot and none from over the tropopause; what a level then holds beyond saturation condenses
    /// and is said in kg/m². What the moving air leaves behind flows out sideways.
    /// </summary>
    /// <param name="inflowHumidity">The vapour of the air that rises into it from under its foot.</param>
    public double Rise(in AirStep step, double frictionMetres, double inflowHumidity)
    {
        var moved = new double[humidity.Length];
        for (var level = FootLevel; level < Levels.Count; level++)
        {
            if (!Owns(level)) continue;
            var middle = OwnMiddle(level);
            var from = middle - step.MpsAt(middle, frictionMetres) * Levels.RisingShare(middle, frictionMetres, AboveCelsius, AloftKelvin) * step.Seconds;
            moved[level] = from <= FootMetres ? inflowHumidity : from >= Levels.TopMetres ? 0 : HumidityFrom(from, inflowHumidity);
        }
        var rained = 0.0;
        for (var level = FootLevel; level < Levels.Count; level++)
        {
            if (!Owns(level)) continue;
            var saturated = HoldsAt(OwnMiddle(level));
            if (moved[level] > saturated)
            {
                rained += (moved[level] - saturated) * OwnMass(level);
                moved[level] = saturated;
            }
            humidity[level] = moved[level];
        }
        return rained;
    }

    private double HumidityFrom(double metres, double inflowHumidity)
    {
        var level = Levels.Containing(metres);
        var middle = OwnMiddle(level);
        if (level == FootLevel && metres < middle)
            return inflowHumidity + (humidity[level] - inflowHumidity) * (metres - FootMetres) / (middle - FootMetres);
        var other = metres < middle ? level - 1 : level + 1;
        if (other < FootLevel || other >= Levels.Count || !Owns(other)) return humidity[level];
        var share = (metres - middle) / (OwnMiddle(other) - middle);
        return humidity[level] + (humidity[other] - humidity[level]) * share;
    }

    private void MoveFoot(double footMetres, double lowerHumidity)
    {
        if (footMetres < FootMetres)
        {
            for (var level = Levels.Containing(footMetres); level < Levels.Count && Levels.Bottom(level) < FootMetres; level++)
            {
                var added = Levels.Mass(Math.Max(footMetres, Levels.Bottom(level)), Math.Min(FootMetres, Levels.Top(level)), AboveCelsius);
                var held = Owns(level) ? OwnMass(level) : 0;
                humidity[level] = held + added > 0 ? (humidity[level] * held + lowerHumidity * added) / (held + added) : lowerHumidity;
            }
        }
        FootMetres = footMetres;
    }

    /// <summary>Loses heat to space: first the lid sinking has put on it, then what its foot holds over where it rests, then what storms have warmed it by aloft.</summary>
    /// <param name="restsCelsius">The coldest its foot comes to rest at.</param>
    public void Radiate(double kelvin, double restsCelsius)
    {
        var over = Math.Max(0, AboveCelsius - restsCelsius);
        var lid = Math.Min(Math.Min(over, kelvin / Column.MeanOfFoot), Math.Max(0, -AloftKelvin) / Column.MeanOfTop);
        MoveAbove(-lid);
        var foot = Math.Min(over - lid, kelvin - lid * Column.MeanOfFoot);
        AboveCelsius -= foot;
        if (AloftKelvin > 0) AloftKelvin = Math.Max(0, AloftKelvin - (kelvin - lid * Column.MeanOfFoot - foot));
    }

    /// <summary>The heat of rain warms it: first its foot, by as much as that is colder than what rises into it, then all the way up.</summary>
    public void WarmAbove(double kelvin, double footShortKelvin)
    {
        var foot = Math.Clamp(footShortKelvin, 0, kelvin);
        AboveCelsius += foot;
        AloftKelvin += kelvin - foot;
    }

    /// <summary>It sinks and warms, or rises and cools: most at its foot, and not at all at its top.</summary>
    public void MoveAbove(double footKelvin)
    {
        AboveCelsius += footKelvin;
        AloftKelvin -= footKelvin * Column.MeanOfTop;
    }
}
