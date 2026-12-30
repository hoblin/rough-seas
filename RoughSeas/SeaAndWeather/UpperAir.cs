using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What a sounding rises through: the temperature and the pressure of a column of air at each height.</summary>
public interface IColumnAir
{
    double SurfacePascals { get; }

    double CelsiusAt(double metres);

    double PascalsAt(double metres);
}

/// <summary>
/// How the air over a place is divided by height: levels of equal mass, each a share of the surface pressure, from the
/// ground up to <c>topSigma</c> of it, as weather models divide theirs (σ levels, Phillips 1957), so the levels are thin
/// near the ground and deep aloft.
/// </summary>
public sealed class AirLevels(Column column, double sigmaStep, double topSigma)
{
    public int Count { get; } = (int)Math.Round((1 - topSigma) / sigmaStep);

    public Column Column => column;

    /// <summary>The share of the surface pressure at a level's foot.</summary>
    public double BottomSigma(int level) => 1 - level * sigmaStep;

    public double TopSigma(int level) => 1 - (level + 1) * sigmaStep;
}

/// <summary>
/// The air from the lower air's cloud base up: each level of it holds its own heat, as potential temperature, and its own
/// vapour, the levels over its foot its own. Air keeps both as it moves: it climbs only with rising air, at its speed,
/// cooling as it rises and warming as it sinks, and sinking air carries it back down and out sideways. Where a level holds
/// more than saturation the excess condenses and its heat warms that level. The pressure at any height is the weight of
/// the air above it, so the heights of the levels follow from their temperatures; under the foot the levels hold the
/// lower air's.
/// </summary>
public sealed class UpperAir : IColumnAir
{
    private const double ReferencePascals = 100000;
    private const double Kappa = Moisture.DryGasConstant / Moisture.SpecificHeat;
    private const double ShapeTop = 0.02;

    private readonly double[] theta;
    private readonly double[] vapour;
    private readonly double[] edgeMetres;

    public UpperAir(AirLevels levels, double surfacePascals, double footPascals, double[] theta, double[] vapour)
    {
        Levels = levels;
        SurfacePascals = surfacePascals;
        FootPascals = footPascals;
        this.theta = theta;
        this.vapour = vapour;
        edgeMetres = new double[levels.Count + 1];
        Measure();
    }

    /// <summary>
    /// A new air's: the column's own temperature by the standard lapse from the air under it, and its vapour at the share of
    /// saturation of that air, falling with pressure as (p / p_s − 0.02) / 0.98, Manabe and Wetherald's (1967) relative
    /// humidity from Möller's climatology.
    /// </summary>
    public static UpperAir Start(AirLevels levels, double surfacePascals, double celsius, double relativeHumidity, double footMetres)
    {
        var (theta, vapour) = (new double[levels.Count], new double[levels.Count]);
        for (var level = 0; level < levels.Count; level++)
        {
            var pascals = surfacePascals * (levels.BottomSigma(level) + levels.TopSigma(level)) / 2;
            var kelvin = Moisture.Kelvin + levels.Column.CelsiusAt(levels.Column.MetresAt(pascals, surfacePascals, celsius), celsius, 0, 0);
            theta[level] = kelvin * Math.Pow(ReferencePascals / pascals, Kappa);
            var shape = Math.Max(0, (pascals / surfacePascals - ShapeTop) / (1 - ShapeTop));
            vapour[level] = Math.Min(1, relativeHumidity * shape) * Moisture.Saturation(kelvin - Moisture.Kelvin, pascals);
        }
        var air = new UpperAir(levels, surfacePascals, surfacePascals, theta, vapour);
        air.FootPascals = air.PascalsAt(footMetres);
        return air;
    }

    public AirLevels Levels { get; }

    public double SurfacePascals { get; private set; }

    /// <summary>Where it begins: the lower air's cloud base as the two last met.</summary>
    public double FootPascals { get; private set; }

    public double FootMetres => MetresAt(FootPascals);

    public double TopMetres => edgeMetres[^1];

    public ReadOnlySpan<double> Thetas => theta;

    public ReadOnlySpan<double> Vapours => vapour;

    public double BottomPascals(int level) => SurfacePascals * Levels.BottomSigma(level);

    public double TopPascals(int level) => SurfacePascals * Levels.TopSigma(level);

    public double OwnBottomPascals(int level) => Math.Min(BottomPascals(level), FootPascals);

    public bool Owns(int level) => TopPascals(level) < FootPascals;

    public int FootLevel => Containing(FootPascals);

    public double OwnMass(int level) => Owns(level) ? (OwnBottomPascals(level) - TopPascals(level)) / Moisture.Gravity : 0;

    public double OwnMiddlePascals(int level) => (OwnBottomPascals(level) + TopPascals(level)) / 2;

    public double HumidityAt(int level) => vapour[level];

    public double ThetaAt(int level) => theta[level];

    public double KelvinAt(int level, double pascals) => theta[level] * Math.Pow(pascals / ReferencePascals, Kappa);

    public double CelsiusAt(double metres)
    {
        var pascals = PascalsAt(metres);
        return KelvinAt(Containing(pascals), pascals) - Moisture.Kelvin;
    }

    /// <summary>The saturation of a level's own air at its middle: over water above freezing and over ice below, where cloud ice grows on the vapour and falls (Bergeron and Findeisen).</summary>
    public double HoldsAt(int level)
    {
        var pascals = OwnMiddlePascals(level);
        return Moisture.CloudSaturation(KelvinAt(level, pascals) - Moisture.Kelvin, pascals);
    }

    public int Containing(double pascals)
    {
        for (var level = 0; level < Levels.Count; level++)
            if (pascals > TopPascals(level)) return level;
        return Levels.Count - 1;
    }

    /// <summary>The height of a pressure, the levels' own thickness by the hypsometric equation, log-pressure within each.</summary>
    public double MetresAt(double pascals)
    {
        if (pascals >= SurfacePascals) return 0;
        var level = Containing(pascals);
        var (bottom, top) = (BottomPascals(level), TopPascals(level));
        if (pascals <= top) return edgeMetres[level + 1];
        return edgeMetres[level] + (edgeMetres[level + 1] - edgeMetres[level]) * Math.Log(bottom / pascals) / Math.Log(bottom / top);
    }

    public double PascalsAt(double metres)
    {
        if (metres <= 0) return SurfacePascals;
        for (var level = 0; level < Levels.Count; level++)
        {
            if (metres > edgeMetres[level + 1]) continue;
            var (bottom, top) = (BottomPascals(level), TopPascals(level));
            return bottom * Math.Pow(top / bottom, (metres - edgeMetres[level]) / (edgeMetres[level + 1] - edgeMetres[level]));
        }
        var last = Levels.Count - 1;
        var kelvin = KelvinAt(last, TopPascals(last));
        return TopPascals(last) * Math.Exp(-Moisture.Gravity * (metres - edgeMetres[^1]) / (Moisture.DryGasConstant * kelvin));
    }

    public double DensityAt(double metres)
    {
        var pascals = PascalsAt(metres);
        return pascals / (Moisture.DryGasConstant * KelvinAt(Containing(pascals), pascals));
    }

    /// <summary>All the vapour of its own air, kg/m².</summary>
    public double Vapour
    {
        get
        {
            var held = 0.0;
            for (var level = 0; level < Levels.Count; level++) held += vapour[level] * OwnMass(level);
            return held;
        }
    }

    /// <summary>The air between two pressures and what it holds, kg/m²: its potential temperature by weight and its vapour.</summary>
    public (double Kg, double ThetaKg, double Vapour) Band(double fromPascals, double toPascals)
    {
        var (kg, thetaKg, held) = (0.0, 0.0, 0.0);
        for (var level = 0; level < Levels.Count; level++)
        {
            var mass = (Math.Min(fromPascals, BottomPascals(level)) - Math.Max(toPascals, TopPascals(level))) / Moisture.Gravity;
            if (mass <= 0) continue;
            kg += mass;
            thetaKg += mass * theta[level];
            held += mass * vapour[level];
        }
        return (kg, thetaKg, held);
    }

    /// <summary>The air over the place it stands on now: the column's whole mass is the surface pressure the pressure field gives there.</summary>
    public void Stand(double surfacePascals, double lowerTheta, double lowerHumidity)
    {
        var footSigma = FootPascals / SurfacePascals;
        SurfacePascals = surfacePascals;
        FootPascals = footSigma * surfacePascals;
        LieOn(lowerTheta, lowerHumidity);
    }

    /// <summary>Gives up a share of the vapour its air holds below a pressure.</summary>
    public void DryBelow(double pascals, double share)
    {
        for (var level = 0; level < Levels.Count; level++)
        {
            if (!Owns(level) || TopPascals(level) >= OwnBottomPascals(level)) continue;
            var below = Math.Max(0, OwnBottomPascals(level) - Math.Max(pascals, TopPascals(level))) / (OwnBottomPascals(level) - TopPascals(level));
            vapour[level] -= vapour[level] * share * below;
        }
    }

    /// <summary>Takes its side of what crosses its foot, then rises or sinks over a stretch; says how much water, kg/m², it could no longer hold.</summary>
    /// <param name="under">The lower air, as it is once it has taken its own side.</param>
    public double Receive(in Crossing crossing, in AirStep step, double frictionMetres, LowerAir under)
    {
        var (lowerTheta, lowerHumidity) = (under.Theta(SurfacePascals), under.Humidity);
        MoveFoot(crossing.FootPascals, lowerTheta, lowerHumidity);
        Add(crossing.FootPascals, crossing.EntrainedToPascals, crossing.EntrainedThetaKg, crossing.EntrainedVapour);
        return Rise(step, frictionMetres, lowerTheta, lowerHumidity);
    }

    /// <summary>
    /// Each level takes the air that rising or sinking brings to it from where it stood a stretch before, with its heat and
    /// its vapour: the lower air's where that lies under its foot, and the top level's dry air from over the top. What a
    /// level then holds beyond saturation condenses, its latent heat warming the level by L / c_p of it, of which only
    /// 1 / (1 + (L / c_p) ∂q_s/∂T) comes out before the warmth it brings stops the rest (Smith 1990); what condenses is said
    /// in kg/m². What the moving air leaves behind flows out sideways.
    /// </summary>
    public double Rise(in AirStep step, double frictionMetres, double inflowTheta, double inflowHumidity)
    {
        var (movedTheta, movedVapour) = (new double[theta.Length], new double[vapour.Length]);
        for (var level = FootLevel; level < Levels.Count; level++)
        {
            if (!Owns(level)) continue;
            var metres = MetresAt(OwnMiddlePascals(level));
            var from = metres - RisingMps(step, metres, frictionMetres) * step.Seconds;
            (movedTheta[level], movedVapour[level]) = From(from, inflowTheta, inflowHumidity);
        }
        var rained = 0.0;
        for (var level = FootLevel; level < Levels.Count; level++)
        {
            if (!Owns(level)) continue;
            (theta[level], vapour[level]) = (movedTheta[level], movedVapour[level]);
            rained += Condense(level) * OwnMass(level);
        }
        Measure();
        return rained;
    }

    /// <summary>
    /// How fast air rises at a height. Where winds meet and where a slope lifts it, as fast as the friction layer's flow
    /// converges below that height, and over the friction layer what continuity leaves, the rising air flowing out
    /// sideways evenly by pressure up to the top: ρ w falls as p − p_top. A low's glide over colder air is the free
    /// troposphere's own ascent, its value that of the middle troposphere, laid out as the first baroclinic mode,
    /// sin(π (p_s − p) / (p_s − p_top)) (Holton and Hakim's two-level model, where ω is reckoned at the middle).
    /// </summary>
    public double RisingMps(in AirStep step, double metres, double frictionMetres)
    {
        if (metres >= TopMetres) return 0;
        var (pascals, top) = (PascalsAt(metres), TopPascals(Levels.Count - 1));
        var mode = Math.Sin(Math.PI * (SurfacePascals - pascals) / (SurfacePascals - top));
        var continuity = 1.0;
        if (metres > frictionMetres)
        {
            var friction = PascalsAt(frictionMetres);
            continuity = DensityAt(frictionMetres) / DensityAt(metres) * (pascals - top) / (friction - top);
        }
        return (step.ConvergeMps * Math.Min(1, metres / frictionMetres) + step.ClimbMps) * continuity + step.GlideMps * mode;
    }

    /// <summary>How fast the air the slope and the glide lift rises at a height: what of it carries the air under it bodily, with nothing flowing in sideways to take its place.</summary>
    public double LiftedMps(in AirStep step, double metres, double frictionMetres) => RisingMps(step with { ConvergeMps = 0 }, metres, frictionMetres);

    /// <summary>The heat of rain, J/m², warms it: first all of it, by as much as its foot is colder than what rises into it, then by height, most aloft, as the warmth of a moist adiabat lies.</summary>
    public void Heat(double joules, double footShortKelvin)
    {
        var (mass, weighted) = (0.0, 0.0);
        var weights = new double[Levels.Count];
        var column = Levels.Column;
        for (var level = 0; level < Levels.Count; level++)
        {
            var own = OwnMass(level);
            if (own <= 0) continue;
            var metres = MetresAt(OwnMiddlePascals(level));
            weights[level] = Math.Clamp((metres - column.WarmsFromMetres) / (column.TropopauseMetres - column.WarmsFromMetres), 0, 1);
            mass += own;
            weighted += own * weights[level];
        }
        if (mass <= 0) return;
        var even = Math.Clamp(footShortKelvin, 0, joules / (Moisture.SpecificHeat * mass));
        var rest = joules - Moisture.SpecificHeat * mass * even;
        for (var level = 0; level < Levels.Count; level++)
        {
            if (OwnMass(level) <= 0) continue;
            var kelvin = even + (weighted > 0 ? rest * weights[level] / (Moisture.SpecificHeat * weighted) : rest / (Moisture.SpecificHeat * mass));
            theta[level] += kelvin * Math.Pow(ReferencePascals / OwnMiddlePascals(level), Kappa);
        }
        Measure();
    }

    /// <summary>Loses heat to space, every level alike, but none below where it comes to rest.</summary>
    /// <param name="restsCelsius">The temperature its rest stands on at the ground: below it, the standard lapse to the tropopause.</param>
    public void Radiate(double kelvin, double restsCelsius, double tropics)
    {
        for (var level = 0; level < Levels.Count; level++)
        {
            if (!Owns(level)) continue;
            var pascals = OwnMiddlePascals(level);
            var rests = Moisture.Kelvin + Levels.Column.CelsiusAt(MetresAt(pascals), restsCelsius, 0, tropics);
            var kelvinNow = KelvinAt(level, pascals);
            if (kelvinNow <= rests) continue;
            theta[level] = Math.Max(rests, kelvinNow - kelvin) * Math.Pow(ReferencePascals / pascals, Kappa);
        }
        Measure();
    }

    private (double Theta, double Vapour) From(double metres, double inflowTheta, double inflowHumidity)
    {
        var foot = FootMetres;
        if (metres <= foot) return (inflowTheta, inflowHumidity);
        var top = Levels.Count - 1;
        if (metres >= TopMetres) return (theta[top], 0);
        var level = Containing(PascalsAt(metres));
        var middle = MetresAt(OwnMiddlePascals(level));
        if (level == FootLevel && metres < middle)
        {
            var share = (metres - foot) / (middle - foot);
            return (inflowTheta + (theta[level] - inflowTheta) * share, inflowHumidity + (vapour[level] - inflowHumidity) * share);
        }
        var other = metres < middle ? level - 1 : level + 1;
        if (other < FootLevel || other > top || !Owns(other)) return (theta[level], vapour[level]);
        var along = (metres - middle) / (MetresAt(OwnMiddlePascals(other)) - middle);
        return (theta[level] + (theta[other] - theta[level]) * along, vapour[level] + (vapour[other] - vapour[level]) * along);
    }

    /// <summary>What a level holds beyond saturation condenses, kg/kg, and warms it.</summary>
    private double Condense(int level)
    {
        var pascals = OwnMiddlePascals(level);
        var celsius = KelvinAt(level, pascals) - Moisture.Kelvin;
        var holds = Moisture.CloudSaturation(celsius, pascals);
        if (vapour[level] <= holds) return 0;
        var perKelvin = Moisture.CloudSaturation(celsius + 0.5, pascals) - Moisture.CloudSaturation(celsius - 0.5, pascals);
        var condensed = (vapour[level] - holds) / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * perKelvin);
        vapour[level] -= condensed;
        theta[level] += Moisture.LatentHeat / Moisture.SpecificHeat * condensed * Math.Pow(ReferencePascals / pascals, Kappa);
        return condensed;
    }

    /// <summary>Under its foot the levels hold the lower air, mixed through: its potential temperature and its vapour.</summary>
    private void LieOn(double lowerTheta, double lowerHumidity)
    {
        for (var level = 0; level < Levels.Count && BottomPascals(level) > FootPascals; level++)
        {
            if (Owns(level)) continue;
            (theta[level], vapour[level]) = (lowerTheta, lowerHumidity);
        }
        Measure();
    }

    private void MoveFoot(double footPascals, double lowerTheta, double lowerHumidity)
    {
        if (footPascals > FootPascals)
        {
            for (var level = 0; level < Levels.Count; level++)
            {
                var added = (Math.Min(footPascals, BottomPascals(level)) - Math.Max(FootPascals, TopPascals(level))) / Moisture.Gravity;
                if (added <= 0) continue;
                var held = OwnMass(level);
                theta[level] = (theta[level] * held + lowerTheta * added) / (held + added);
                vapour[level] = (vapour[level] * held + lowerHumidity * added) / (held + added);
            }
        }
        FootPascals = footPascals;
        LieOn(lowerTheta, lowerHumidity);
    }

    private void Add(double fromPascals, double toPascals, double thetaKg, double held)
    {
        var (kg, _, _) = Band(fromPascals, toPascals);
        if (kg <= 0) return;
        for (var level = 0; level < Levels.Count; level++)
        {
            var mass = (Math.Min(fromPascals, BottomPascals(level)) - Math.Max(toPascals, TopPascals(level))) / Moisture.Gravity;
            if (mass <= 0 || OwnMass(level) <= 0) continue;
            var share = mass / kg / OwnMass(level);
            theta[level] += thetaKg * share;
            vapour[level] = Math.Max(0, vapour[level] + held * share);
        }
        Measure();
    }

    private void Measure()
    {
        for (var level = 0; level < Levels.Count; level++)
        {
            var (bottom, top) = (BottomPascals(level), TopPascals(level));
            var kelvin = KelvinAt(level, (bottom + top) / 2);
            edgeMetres[level + 1] = edgeMetres[level] + Moisture.DryGasConstant * kelvin / Moisture.Gravity * Math.Log(bottom / top);
        }
    }
}
