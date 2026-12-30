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
    /// How fast air rises at a height. Where winds meet and where a slope lifts it, as fast as the friction layer's flow
    /// converges below that height, and over the friction layer what continuity leaves, the rising air flowing out
    /// sideways evenly by pressure up to the tropopause: ρ w falls as p − p_top. A low's glide over colder air is the free
    /// troposphere's own ascent, its value that of the middle troposphere, laid out as the first baroclinic mode,
    /// sin(π (p_s − p) / (p_s − p_top)) (Holton and Hakim's two-level model, where ω is reckoned at the middle).
    /// </summary>
    public double RisingMps(in AirStep step, double metres, double frictionMetres, double columnCelsius, double aloftKelvin)
    {
        if (metres >= topMetres) return 0;
        var (pascals, top) = (Pascals(metres, columnCelsius), Pascals(topMetres, columnCelsius));
        var mode = Math.Sin(Math.PI * (surfacePascals - pascals) / (surfacePascals - top));
        var continuity = 1.0;
        if (metres > frictionMetres)
        {
            var friction = Pascals(frictionMetres, columnCelsius);
            continuity = Density(frictionMetres, columnCelsius, aloftKelvin) / Density(metres, columnCelsius, aloftKelvin) * (pascals - top) / (friction - top);
        }
        return (step.ConvergeMps * Math.Min(1, metres / frictionMetres) + step.ClimbMps) * continuity + step.GlideMps * mode;
    }

    /// <summary>How fast the air the slope and the glide lift rises at a height: what of it carries the air under it bodily, with nothing flowing in sideways to take its place.</summary>
    public double LiftedMps(in AirStep step, double metres, double frictionMetres, double columnCelsius, double aloftKelvin) =>
        RisingMps(step with { ConvergeMps = 0 }, metres, frictionMetres, columnCelsius, aloftKelvin);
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

    /// <summary>Gives up a share of the vapour its air holds below a height.</summary>
    public void DryBelow(double metres, double share)
    {
        for (var level = FootLevel; level < Levels.Count && Levels.Bottom(level) < metres; level++)
        {
            if (!Owns(level)) continue;
            var below = Levels.Mass(OwnBottom(level), Math.Min(metres, Levels.Top(level)), AboveCelsius);
            humidity[level] -= humidity[level] * share * below / OwnMass(level);
        }
    }

    private void Add(double from, double to, double vapour)
    {
        var (kg, _) = Band(from, to);
        if (kg <= 0) return;
        for (var level = Levels.Containing(from); level < Levels.Count && Levels.Bottom(level) < to; level++)
        {
            var share = Levels.Mass(Math.Max(from, Levels.Bottom(level)), Math.Min(to, Levels.Top(level)), AboveCelsius) / kg;
            humidity[level] = Math.Max(0, humidity[level] + vapour * share / OwnMass(level));
        }
    }

    /// <summary>Takes its side of what crosses its foot, then rises or sinks over a stretch; says how much water, kg/m², it could no longer hold.</summary>
    public double Receive(in Crossing crossing, in AirStep step, double frictionMetres)
    {
        MoveFoot(crossing.FootMetres, crossing.InflowHumidity);
        Add(crossing.FootMetres, crossing.EntrainedToMetres, crossing.EntrainedVapour);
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
            var from = middle - Levels.RisingMps(step, middle, frictionMetres, AboveCelsius, AloftKelvin) * step.Seconds;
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
