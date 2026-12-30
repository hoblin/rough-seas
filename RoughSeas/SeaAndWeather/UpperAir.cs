using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// How cloud water grows to rain: a cloud holds what condenses in drops of about 10 µm, which don't fall, until they grow
/// to raindrops. Warm cloud water turns to rain at A q_c^α N^−β kg/kg a second, q_c its water and N its drops a cubic
/// centimetre (Khairoutdinov and Kogan 2000, MWR 128, fitted to drop spectra under marine stratocumulus), fewer drops
/// over the sea than over land (Miles, Verlinde and Clothiaux 2000, JAS 57), so a marine cloud rains sooner. Ice below
/// freezing gathers into snow at a e^(b T_c) of what it holds over a threshold (Lin, Farley and Orville 1983, JCAM 22).
/// The share of a stretch is 1 − e^(−Δt/τ), τ the water over its rate.
/// </summary>
public class DropsLaw
{
    public double WarmFactor;
    public double WarmWaterPower;
    public double WarmDropsPower;
    public double MarineDropsPerCubicCentimetre;
    public double ContinentalDropsPerCubicCentimetre;
    public double IcePerSecond;
    public double IcePerKelvin;
    public double IceThreshold;

    /// <summary>The share of so much cloud water, kg/kg, that grows to rain over a stretch.</summary>
    public double Share(double celsius, double water, double seaShare, double seconds) =>
        water > 0 ? 1 - Math.Exp(-PerSecond(celsius, water, seaShare) * seconds) : 0;

    /// <summary>How fast so much cloud water grows to rain, as a share of it a second.</summary>
    public double PerSecond(double celsius, double water, double seaShare)
    {
        if (water <= 0) return 0;
        if (celsius < 0) return IcePerSecond * Math.Exp(IcePerKelvin * celsius) * Math.Max(0, water - IceThreshold) / water;
        var drops = seaShare * MarineDropsPerCubicCentimetre + (1 - seaShare) * ContinentalDropsPerCubicCentimetre;
        return WarmFactor * Math.Pow(water, WarmWaterPower) * Math.Pow(drops, -WarmDropsPower) / water;
    }
}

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
public sealed class AirLevels(Column column, double sigmaStep, double topSigma, DropsLaw drops)
{
    public DropsLaw Drops => drops;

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
    private readonly double[] cloud;
    private readonly double[] edgeMetres;

    public UpperAir(AirLevels levels, double surfacePascals, double footPascals, double[] theta, double[] vapour, double[] cloud)
    {
        this.cloud = cloud;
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
        var air = new UpperAir(levels, surfacePascals, surfacePascals, theta, vapour, new double[levels.Count]);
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

    public ReadOnlySpan<double> Clouds => cloud;

    /// <summary>A level's cloud water, kg/kg: what has condensed and not yet grown to rain.</summary>
    public double CloudAt(int level) => cloud[level];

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
    public (double Kg, double ThetaKg, double Vapour, double Cloud) Band(double fromPascals, double toPascals)
    {
        var (kg, thetaKg, held, water) = (0.0, 0.0, 0.0, 0.0);
        for (var level = 0; level < Levels.Count; level++)
        {
            var mass = (Math.Min(fromPascals, BottomPascals(level)) - Math.Max(toPascals, TopPascals(level))) / Moisture.Gravity;
            if (mass <= 0) continue;
            kg += mass;
            thetaKg += mass * theta[level];
            water += mass * cloud[level];
            held += mass * vapour[level];
        }
        return (kg, thetaKg, held, water);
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

    /// <summary>Takes its side of what crosses its foot, then rises or sinks over a stretch; says how much of its cloud water, kg/m², grew to rain.</summary>
    /// <param name="under">The lower air, as it is once it has taken its own side.</param>
    public double Receive(in Crossing crossing, in AirStep step, double frictionMetres, LowerAir under)
    {
        var (lowerTheta, lowerHumidity) = (under.Theta(SurfacePascals), under.Humidity + under.Fog);
        MoveFoot(crossing.FootPascals, lowerTheta, lowerHumidity);
        Add(crossing.FootPascals, crossing.EntrainedToPascals, crossing.EntrainedThetaKg, crossing.EntrainedVapour, -crossing.EntrainedCloud);
        return Rise(step, frictionMetres, lowerTheta, lowerHumidity);
    }

    /// <summary>
    /// The air rises or sinks over a stretch, carrying its heat, its vapour and its cloud water across the faces of the
    /// levels as much air as crosses them, ρ w Δt, so what one level gives the next takes; the lower air's rises into its
    /// foot where winds meet or a glide draws it, and dry air comes down from over the top. Rising air the faces don't carry
    /// on flows out sideways, and air flows in from the sides where they carry more, as more of the same. Then each level
    /// comes to saturation, and a share of its cloud water grows to rain, said in kg/m².
    /// </summary>
    public double Rise(in AirStep step, double frictionMetres, double inflowTheta, double inflowHumidity)
    {
        var count = Levels.Count;
        var crossing = new double[count + 1];
        for (var face = FootLevel + 1; face <= count; face++)
        {
            var pascals = face == count ? TopPascals(count - 1) : BottomPascals(face);
            var metres = MetresAt(pascals);
            crossing[face] = DensityAt(metres) * RisingMps(step, metres, frictionMetres) * step.Seconds;
        }
        var foot = FootMetres;
        crossing[FootLevel] = Math.Max(0, DensityAt(foot) * RisingMps(step with { ClimbMps = 0 }, foot, frictionMetres) * step.Seconds);
        var steps = 1;
        for (var level = FootLevel; level < count; level++)
        {
            var mass = OwnMass(level);
            if (mass <= 0) continue;
            steps = Math.Max(steps, (int)Math.Ceiling(Math.Max(Math.Abs(crossing[level]), Math.Abs(crossing[level + 1])) / mass));
        }
        for (var i = 0; i < steps; i++)
        {
            var (thetaWas, vapourWas, cloudWas) = ((double[])theta.Clone(), (double[])vapour.Clone(), (double[])cloud.Clone());
            for (var level = FootLevel; level < count; level++)
            {
                var mass = OwnMass(level);
                if (mass <= 0) continue;
                var (up, down) = (Math.Max(0, crossing[level]) / steps / mass, Math.Max(0, -crossing[level + 1]) / steps / mass);
                var below = level == FootLevel ? (inflowTheta, inflowHumidity, 0.0) : (thetaWas[level - 1], vapourWas[level - 1], cloudWas[level - 1]);
                var above = level + 1 < count ? (thetaWas[level + 1], vapourWas[level + 1], cloudWas[level + 1]) : (thetaWas[level], 0.0, 0.0);
                theta[level] += up * (below.Item1 - thetaWas[level]) + down * (above.Item1 - thetaWas[level]);
                vapour[level] += up * (below.Item2 - vapourWas[level]) + down * (above.Item2 - vapourWas[level]);
                cloud[level] += up * (below.Item3 - cloudWas[level]) + down * (above.Item3 - cloudWas[level]);
            }
        }
        var rained = 0.0;
        for (var level = FootLevel; level < count; level++)
        {
            if (!Owns(level)) continue;
            Settle(level);
            var grown = cloud[level] * Levels.Drops.Share(KelvinAt(level, OwnMiddlePascals(level)) - Moisture.Kelvin, cloud[level], step.Under.SeaShare, step.Seconds);
            cloud[level] -= grown;
            rained += grown * OwnMass(level);
        }
        Measure();
        return rained;
    }

    /// <summary>How far its air under its lowest cloud falls short of saturation, kg/m², and the mean of p / p_s there by weight.</summary>
    public (double Kg, double PressureShare) ShortfallUnderCloud()
    {
        var (kg, weighted, mass) = (0.0, 0.0, 0.0);
        for (var level = FootLevel; level < Levels.Count && cloud[level] <= 0; level++)
        {
            if (!Owns(level)) continue;
            var pascals = OwnMiddlePascals(level);
            var own = OwnMass(level);
            kg += Lacks(level, pascals) * own;
            weighted += own * pascals / SurfacePascals;
            mass += own;
        }
        return (kg, mass > 0 ? weighted / mass : 1);
    }

    /// <summary>Takes so much evaporated rain, kg/m², into its air under its lowest cloud, each level by what it falls short of saturation, cooled by the heat it took to evaporate.</summary>
    public void EvaporateUnderCloud(double kilograms)
    {
        var (shortfall, _) = ShortfallUnderCloud();
        if (shortfall <= 0 || kilograms <= 0) return;
        for (var level = FootLevel; level < Levels.Count && cloud[level] <= 0; level++)
        {
            if (!Owns(level)) continue;
            var pascals = OwnMiddlePascals(level);
            var taken = kilograms * Lacks(level, pascals) / shortfall;
            vapour[level] += taken;
            theta[level] -= Moisture.LatentHeat / Moisture.SpecificHeat * taken * Math.Pow(ReferencePascals / pascals, Kappa);
        }
        Measure();
    }

    /// <summary>How much a level's air takes up before it saturates, kg/kg, the cold of evaporating it counted: (q_s − q) / (1 + (L / c_p) ∂q_s/∂T).</summary>
    private double Lacks(int level, double pascals)
    {
        var celsius = KelvinAt(level, pascals) - Moisture.Kelvin;
        return Math.Max(0, Moisture.Saturation(celsius, pascals) - vapour[level])
               / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * Moisture.SaturationPerKelvin(celsius, pascals));
    }

    /// <summary>How fast its cloud water grows to rain now, kg/m² a second.</summary>
    public double RainingPerSecond(double seaShare)
    {
        var raining = 0.0;
        for (var level = FootLevel; level < Levels.Count; level++)
            if (Owns(level))
                raining += cloud[level] * OwnMass(level) * Levels.Drops.PerSecond(KelvinAt(level, OwnMiddlePascals(level)) - Moisture.Kelvin, cloud[level], seaShare);
        return raining;
    }

    /// <summary>
    /// How fast air rises at a height. Where winds meet and where a slope lifts it, as fast as the friction layer's flow
    /// converges below that height, and over the friction layer what continuity leaves, the rising air flowing out
    /// sideways evenly by pressure up to the top: ρ w falls as p − p_top. A low's glide over colder air is the free
    /// troposphere's own ascent, its value that of the middle troposphere, its ω laid out as the first baroclinic mode,
    /// sin(π (p_s − p) / (p_s − p_top)) (Holton and Hakim's two-level model, where ω is reckoned at the middle), so w
    /// goes as that over the density.
    /// </summary>
    public double RisingMps(in AirStep step, double metres, double frictionMetres)
    {
        if (metres >= TopMetres) return 0;
        var (pascals, top) = (PascalsAt(metres), TopPascals(Levels.Count - 1));
        var middle = (SurfacePascals + top) / 2;
        var mode = Math.Sin(Math.PI * (SurfacePascals - pascals) / (SurfacePascals - top)) * DensityAt(MetresAt(middle)) / DensityAt(metres);
        var continuity = 1.0;
        if (metres > frictionMetres)
        {
            var friction = PascalsAt(frictionMetres);
            continuity = DensityAt(frictionMetres) / DensityAt(metres) * (pascals - top) / (friction - top);
        }
        return (step.ConvergeMps * Math.Min(1, metres / frictionMetres) + step.ClimbMps) * continuity + step.GlideMps * mode;
    }


    /// <summary>The heat of rain, J/m², warms its troposphere: first all of it, by as much as its foot is colder than what rises into it, then by height, most under the tropopause, as the warmth of a moist adiabat lies.</summary>
    public void Heat(double joules, double footShortKelvin, double tropics)
    {
        var (mass, weighted) = (0.0, 0.0);
        var weights = new double[Levels.Count];
        var column = Levels.Column;
        for (var level = 0; level < Levels.Count; level++)
        {
            var own = OwnMass(level);
            if (own <= 0 || MetresAt(OwnMiddlePascals(level)) > column.Tropopause(tropics)) continue;
            var metres = MetresAt(OwnMiddlePascals(level));
            var tropopause = column.Tropopause(tropics);
            if (metres > tropopause) continue;
            weights[level] = Math.Max(0, (metres - column.WarmsFromMetres) / (tropopause - column.WarmsFromMetres));
            mass += own;
            weighted += own * weights[level];
        }
        if (mass <= 0) return;
        var even = Math.Clamp(footShortKelvin, 0, joules / (Moisture.SpecificHeat * mass));
        var rest = joules - Moisture.SpecificHeat * mass * even;
        for (var level = 0; level < Levels.Count; level++)
        {
            if (OwnMass(level) <= 0 || MetresAt(OwnMiddlePascals(level)) > column.Tropopause(tropics)) continue;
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

    /// <summary>A level comes to saturation: its vapour over it condenses into cloud water, its cloud water under it evaporates, and the latent heat warms or cools it.</summary>
    private void Settle(int level)
    {
        var pascals = OwnMiddlePascals(level);
        var celsius = KelvinAt(level, pascals) - Moisture.Kelvin;
        var holds = Moisture.CloudSaturation(celsius, pascals);
        var perKelvin = Moisture.CloudSaturation(celsius + 0.5, pascals) - Moisture.CloudSaturation(celsius - 0.5, pascals);
        var heat = Moisture.CloudHeat(celsius);
        var condensed = Math.Max(-cloud[level], (vapour[level] - holds) / (1 + heat / Moisture.SpecificHeat * perKelvin));
        vapour[level] -= condensed;
        cloud[level] += condensed;
        theta[level] += heat / Moisture.SpecificHeat * condensed * Math.Pow(ReferencePascals / pascals, Kappa);
    }

    /// <summary>Under its foot the levels hold the lower air, mixed through: its potential temperature and its vapour.</summary>
    private void LieOn(double lowerTheta, double lowerHumidity)
    {
        for (var level = 0; level < Levels.Count && BottomPascals(level) > FootPascals; level++)
        {
            if (Owns(level)) continue;
            (theta[level], vapour[level], cloud[level]) = (lowerTheta, lowerHumidity, 0);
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
                cloud[level] = cloud[level] * held / (held + added);
            }
        }
        FootPascals = footPascals;
        LieOn(lowerTheta, lowerHumidity);
    }

    private void Add(double fromPascals, double toPascals, double thetaKg, double held, double water)
    {
        var (kg, _, _, _) = Band(fromPascals, toPascals);
        if (kg <= 0) return;
        for (var level = 0; level < Levels.Count; level++)
        {
            var mass = (Math.Min(fromPascals, BottomPascals(level)) - Math.Max(toPascals, TopPascals(level))) / Moisture.Gravity;
            if (mass <= 0 || OwnMass(level) <= 0) continue;
            var share = mass / kg / OwnMass(level);
            theta[level] += thetaKg * share;
            vapour[level] = Math.Max(0, vapour[level] + held * share);
            cloud[level] = Math.Max(0, cloud[level] + water * share);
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
