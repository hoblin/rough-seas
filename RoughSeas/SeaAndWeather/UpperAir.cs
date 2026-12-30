using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// How cloud water grows to rain and snow: a cloud holds what condenses in drops of about 10 µm, which don't fall, until
/// they grow. Warm drops grow to rain by coalescing, A q_c^α N^−β kg/kg a second, N the drops a cubic centimetre, fewer
/// over the sea than over land, and the rain falling through a level gathers its cloud water, C (q_c q_r)^γ
/// (Khairoutdinov and Kogan 2000), q_r the rain the flux from above holds as it falls at Kessler's speed,
/// V = a (ρ q_r)^b (ρ₀ / ρ)^½ (Klemp and Wilhelmson 1978, eq. 2.15). Cloud ice falls as it grows, at
/// V = c (ρ q_i)^d (Heymsfield and Donner 1990), and leaves its level as snow. Between freezing and −23 °C a cloud is
/// water and ice by <see cref="Moisture.LiquidShare"/>, each part growing to rain its own way.
/// </summary>
public class DropsLaw
{
    public double WarmFactor;
    public double WarmWaterPower;
    public double WarmDropsPower;
    public double MarineDropsPerCubicCentimetre;
    public double ContinentalDropsPerCubicCentimetre;
    public double AccretionFactor;
    public double AccretionPower;
    public double RainFallFactor;
    public double RainFallPower;
    public double IceFallFactor;
    public double IceFallPower;

    private const double GramsPerKg = 1000;
    private const double CubicCentimetresPerCubicMetre = 1e6;

    /// <summary>How fast a level's cloud water, kg/kg, grows to rain or falls as snow, a share of it a second, under the rain falling into it from above, kg m⁻² s⁻¹.</summary>
    /// <param name="density">The level's air, kg/m³, and <paramref name="surfaceDensity"/> the air's at the ground.</param>
    /// <param name="thickMetres">How deep the level is, which falling ice crosses.</param>
    public double PerSecond(double celsius, double water, double seaShare, double rainingAbove, double density, double surfaceDensity, double thickMetres)
    {
        if (water <= 0) return 0;
        var (liquid, ice) = (Moisture.LiquidShare(celsius) * water, (1 - Moisture.LiquidShare(celsius)) * water);
        var falling = ice > 0 ? ice * IceFallFactor * Math.Pow(density * ice, IceFallPower) / thickMetres : 0;
        if (liquid <= 0) return falling / water;
        var drops = seaShare * MarineDropsPerCubicCentimetre + (1 - seaShare) * ContinentalDropsPerCubicCentimetre;
        var coalescing = WarmFactor * Math.Pow(liquid, WarmWaterPower) * Math.Pow(drops, -WarmDropsPower);
        var gathering = rainingAbove > 0 ? AccretionFactor * Math.Pow(liquid * RainWater(rainingAbove, density, surfaceDensity), AccretionPower) : 0;
        return (coalescing + gathering + falling) / water;
    }

    /// <summary>The rain a flux holds in air of a density, kg/kg: ρ q_r V = P with Kessler's V, ρ q_r in g cm⁻³ as his law takes it.</summary>
    private double RainWater(double raining, double density, double surfaceDensity)
    {
        var gramsPerCubicCentimetre = Math.Pow(raining / (GramsPerKg * RainFallFactor * Math.Sqrt(surfaceDensity / density)), 1 / (1 + RainFallPower));
        return gramsPerCubicCentimetre * CubicCentimetresPerCubicMetre / GramsPerKg / density;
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
/// How the air over every place is divided by height: levels of equal mass, each a share of the surface pressure, from
/// the ground up to <c>topSigma</c> of it (σ levels, Phillips 1957), thin near the ground and deep aloft. It owns no air
/// and no state that changes: it is the shared geometry <see cref="UpperAir"/> fills, and carries the law by which cloud
/// water grows to rain (<see cref="DropsLaw"/>) and the column's lapse and tropopause (<see cref="Column"/>).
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
/// The storing layer of the air over a place (see <see cref="Air"/>): all the air from the lower air's cloud base, its
/// foot, to the top of the levels, the only air that holds cloud.
/// It owns the column's surface pressure, where its foot stands, and the heat (as potential temperature), the vapour and
/// the cloud water of each of its levels, and is the only one to change them: it stands on the pressure the field gives
/// (<see cref="Stand"/>), takes its side of what crosses its foot and rises or sinks (<see cref="Receive"/>,
/// <see cref="Rise"/>), gives its cloud water to rain by <see cref="DropsLaw"/>, is warmed by storms' rain
/// (<see cref="Heat"/>), radiates (<see cref="Radiate"/>), takes rain evaporating under its cloud
/// (<see cref="EvaporateUnderCloud"/>) and gives storms its vapour (<see cref="DryBelow"/>).
/// Others read it through what it states: the temperature and pressure at any height, as <see cref="IColumnAir"/> for a
/// storm's sounding; the air and water between two pressures; how far its air under its cloud falls short of saturation.
/// The levels under its foot hold the lower air's state as it lies under it, read, not owned.
/// </summary>
public sealed class UpperAir : IColumnAir
{
    private const double ReferencePascals = 100000;
    private const double Kappa = Moisture.DryGasConstant / Moisture.SpecificHeat;
    private const double DryTopSigma = 0.02;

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
    /// A new air's upper air: the column's own temperature by the standard lapse from the air under it, and its vapour at the share of
    /// saturation of that air, falling with pressure as (p / p_s − 0.02) / 0.98, Manabe and Wetherald's (1967) relative
    /// humidity from Möller's climatology.
    /// </summary>
    public static UpperAir Start(AirLevels levels, double surfacePascals, double celsius, double relativeHumidity, double footMetres)
    {
        var (theta, vapour) = (new double[levels.Count], new double[levels.Count]);
        for (var level = 0; level < levels.Count; level++)
        {
            var pascals = surfacePascals * (levels.BottomSigma(level) + levels.TopSigma(level)) / 2;
            var kelvin = Moisture.Kelvin + levels.Column.CelsiusAt(levels.Column.MetresAt(pascals, surfacePascals, celsius), celsius, tropics: 0);
            theta[level] = kelvin * Math.Pow(ReferencePascals / pascals, Kappa);
            var shape = Math.Max(0, (pascals / surfacePascals - DryTopSigma) / (1 - DryTopSigma));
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

    /// <summary>The air between two pressures and what it holds, kg/m²: its potential temperature by weight, its vapour and its cloud water.</summary>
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
    public void Stand(double surfacePascals, LowerAir under)
    {
        var footSigma = FootPascals / SurfacePascals;
        SurfacePascals = surfacePascals;
        FootPascals = footSigma * surfacePascals;
        LieOn(under.Theta(surfacePascals), under.Humidity, under.Fog);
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
    /// <param name="under">The lower air, as it is once it has taken its own side; its fog comes up as cloud water.</param>
    /// <param name="tropopauseMetres">The tropopause over the place, where nothing rises.</param>
    public double Receive(in Crossing crossing, in AirStep step, double frictionMetres, double tropopauseMetres, LowerAir under)
    {
        var (lowerTheta, lowerHumidity, lowerFog) = (under.Theta(SurfacePascals), under.Humidity, under.Fog);
        MoveFoot(crossing.FootPascals, lowerTheta, lowerHumidity, lowerFog);
        Add(crossing.FootPascals, crossing.EntrainedToPascals, crossing.EntrainedThetaKg, crossing.EntrainedVapour, -crossing.EntrainedCloud);
        return Rise(step, frictionMetres, tropopauseMetres, lowerTheta, lowerHumidity, lowerFog);
    }

    /// <summary>
    /// The air rises or sinks over a stretch, carrying its heat, its vapour and its cloud water across the faces of the
    /// levels as much air as crosses them, ρ w Δt, so what one level gives the next takes; the lower air's rises into its
    /// foot where winds meet or a glide draws it. Rising air the faces don't carry on flows out sideways, and air flows in
    /// from the sides where they carry more, as more of the same. Then each level comes to saturation, and its cloud water
    /// grows to rain as it gathers over the stretch: of what it held, a share 1 − e^(−x) rains, and of what condensed
    /// through the stretch, 1 − (1 − e^(−x)) / x, x being Δt over its time to rain. What rains is said in kg/m².
    /// </summary>
    public double Rise(in AirStep step, double frictionMetres, double tropopauseMetres, double inflowTheta, double inflowHumidity, double inflowCloud)
    {
        var count = Levels.Count;
        var crossing = new double[count + 1];
        for (var face = FootLevel + 1; face <= count; face++)
        {
            var pascals = face == count ? TopPascals(count - 1) : BottomPascals(face);
            var metres = MetresAt(pascals);
            crossing[face] = DensityAt(metres) * RisingMps(step, metres, frictionMetres, tropopauseMetres) * step.Seconds;
        }
        var foot = FootMetres;
        crossing[FootLevel] = Math.Max(0, DensityAt(foot) * RisingMps(step with { ClimbMps = 0 }, foot, frictionMetres, tropopauseMetres) * step.Seconds);
        var steps = 1;
        for (var level = FootLevel; level < count; level++)
        {
            if (OwnMass(level) <= 0) continue;
            var mass = (BottomPascals(level) - TopPascals(level)) / Moisture.Gravity;
            steps = Math.Max(steps, (int)Math.Ceiling((Math.Max(0, crossing[level]) + Math.Max(0, -crossing[level + 1])) / mass));
        }
        for (var i = 0; i < steps; i++)
        {
            var (thetaWas, vapourWas, cloudWas) = ((double[])theta.Clone(), (double[])vapour.Clone(), (double[])cloud.Clone());
            for (var level = FootLevel; level < count; level++)
            {
                var mass = OwnMass(level);
                if (mass <= 0) continue;
                var (up, down) = (Math.Max(0, crossing[level]) / steps / mass, Math.Max(0, -crossing[level + 1]) / steps / mass);
                // The foot's level may hold a sliver of its own air: what flows in replaces it whole, at most.
                if (up + down > 1) (up, down) = (up / (up + down), down / (up + down));
                var below = level == FootLevel ? (inflowTheta, inflowHumidity, inflowCloud) : (thetaWas[level - 1], vapourWas[level - 1], cloudWas[level - 1]);
                var above = level + 1 < count ? (thetaWas[level + 1], vapourWas[level + 1], cloudWas[level + 1]) : (thetaWas[level], 0.0, 0.0);
                theta[level] += up * (below.Item1 - thetaWas[level]) + down * (above.Item1 - thetaWas[level]);
                vapour[level] += up * (below.Item2 - vapourWas[level]) + down * (above.Item2 - vapourWas[level]);
                cloud[level] += up * (below.Item3 - cloudWas[level]) + down * (above.Item3 - cloudWas[level]);
            }
        }
        var condensed = new double[count];
        for (var level = FootLevel; level < count; level++)
            if (Owns(level)) condensed[level] = Math.Max(0, Settle(level));
        var rained = 0.0;
        for (var level = count - 1; level >= FootLevel; level--)
        {
            if (!Owns(level) || step.Seconds <= 0) continue;
            var x = GrowsPerSecond(level, step.Under.SeaShare, rained / step.Seconds) * step.Seconds;
            if (x <= 0) continue;
            var held = cloud[level] - condensed[level];
            var grown = held * (1 - Math.Exp(-x)) + condensed[level] * (1 - (1 - Math.Exp(-x)) / x);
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

    private double GrowsPerSecond(int level, double seaShare, double rainingAbove)
    {
        var pascals = OwnMiddlePascals(level);
        var thick = MetresAt(TopPascals(level)) - MetresAt(OwnBottomPascals(level));
        return Levels.Drops.PerSecond(KelvinAt(level, pascals) - Moisture.Kelvin, cloud[level], seaShare, rainingAbove, DensityAt(MetresAt(pascals)), DensityAt(0), thick);
    }

    /// <summary>
    /// How fast air rises at a height. Where winds meet and where a slope lifts it, as fast as the friction layer's flow
    /// converges below that height, and over the friction layer what continuity leaves, the rising air flowing out
    /// sideways evenly by pressure up to the tropopause, where nothing rises: ρ w falls as p − p_top. A low's glide over colder air is the free
    /// troposphere's own ascent, its value that of the middle troposphere, its ω laid out as the first baroclinic mode,
    /// sin(π (p_s − p) / (p_s − p_top)) (Holton and Hakim's two-level model, where ω is reckoned at the middle), so w
    /// goes as that over the density.
    /// </summary>
    public double RisingMps(in AirStep step, double metres, double frictionMetres, double tropopauseMetres)
    {
        if (metres >= Math.Min(TopMetres, tropopauseMetres)) return 0;
        var (pascals, top) = (PascalsAt(metres), PascalsAt(Math.Min(TopMetres, tropopauseMetres)));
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
            var (metres, tropopause) = (MetresAt(OwnMiddlePascals(level)), column.Tropopause(tropics));
            if (own <= 0 || metres > tropopause) continue;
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

    /// <summary>Its troposphere loses heat to space, every level alike, but none below where it comes to rest.</summary>
    /// <param name="restsCelsius">The temperature its rest stands on at the ground: below it, the standard lapse to the tropopause.</param>
    public void Radiate(double kelvin, double restsCelsius, double tropics)
    {
        for (var level = 0; level < Levels.Count; level++)
        {
            if (!Owns(level)) continue;
            var pascals = OwnMiddlePascals(level);
            if (MetresAt(pascals) > Levels.Column.Tropopause(tropics)) continue;
            var rests = Moisture.Kelvin + Levels.Column.CelsiusAt(MetresAt(pascals), restsCelsius, tropics);
            var kelvinNow = KelvinAt(level, pascals);
            if (kelvinNow <= rests) continue;
            theta[level] = Math.Max(rests, kelvinNow - kelvin) * Math.Pow(ReferencePascals / pascals, Kappa);
        }
        Measure();
    }

    /// <summary>
    /// A level comes to saturation, over water and over ice by its share of each: its vapour over it condenses into cloud
    /// water, its cloud water under it evaporates, and the latent heat of condensation warms or cools it. The heat of
    /// freezing is left out on every passage alike, so what it would give on the way to ice it never takes back on the way to
    /// water.
    /// </summary>
    /// <returns>What condensed, kg/kg; what evaporated where negative.</returns>
    private double Settle(int level)
    {
        var pascals = OwnMiddlePascals(level);
        var celsius = KelvinAt(level, pascals) - Moisture.Kelvin;
        var holds = Moisture.MixedSaturation(celsius, pascals);
        var perKelvin = Moisture.MixedSaturation(celsius + 0.5, pascals) - Moisture.MixedSaturation(celsius - 0.5, pascals);
        var condensed = Math.Max(-cloud[level], (vapour[level] - holds) / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * perKelvin));
        vapour[level] -= condensed;
        cloud[level] += condensed;
        theta[level] += Moisture.LatentHeat / Moisture.SpecificHeat * condensed * Math.Pow(ReferencePascals / pascals, Kappa);
        return condensed;
    }

    /// <summary>Under its foot the levels hold the lower air, mixed through: its potential temperature and its vapour.</summary>
    private void LieOn(double lowerTheta, double lowerHumidity, double lowerFog)
    {
        for (var level = 0; level < Levels.Count && BottomPascals(level) > FootPascals; level++)
        {
            if (Owns(level)) continue;
            (theta[level], vapour[level], cloud[level]) = (lowerTheta, lowerHumidity, lowerFog);
        }
        Measure();
    }

    /// <summary>
    /// Stands on a lower air as deep as its own life left it. Two layers traced apart meet here with no crossing: where the
    /// foot rises, the levels under it take the lower air's state and what this air held there is not handed over; where it
    /// sinks, the band it now spans takes in the lower air's state.
    /// </summary>
    public void Rest(double footPascals, LowerAir under) => MoveFoot(footPascals, under.Theta(SurfacePascals), under.Humidity, under.Fog);

    private void MoveFoot(double footPascals, double lowerTheta, double lowerHumidity, double lowerFog)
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
                cloud[level] = (cloud[level] * held + lowerFog * added) / (held + added);
            }
        }
        FootPascals = footPascals;
        LieOn(lowerTheta, lowerHumidity, lowerFog);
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
