using System;
using System.Collections.Generic;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The column a parcel rises through. It cools at the standard lapse rate up to the tropopause and holds its temperature
/// above. What it is warmer by than its foot would have it comes in above the lowest kilometre and grows evenly to the
/// tropopause, as the warmth of a moist adiabat does, which is where storms in the tropics bring it by themselves.
/// </summary>
public class Column(SoundingConfig config)
{
    private const int LclHalvings = 30;
    private const double Rounding = 1e-6;

    /// <summary>The mean over all its air, by weight, of what is the same through the lowest kilometre and falls away evenly from there to nothing at its top, over its foot's: most of its air lies low. 0.645 in the standard atmosphere up to 11 km, 0.68 up to 16.</summary>
    public const double MeanOfFoot = 0.65;

    /// <summary>The same mean of what grows evenly from nothing at the lowest kilometre's top, over what it is at its own.</summary>
    public const double MeanOfTop = 1 - MeanOfFoot;

    private double Lapse => config.LapseKelvinPerKm / 1000;

    /// <summary>
    /// How much a metre of sinking warms the column's foot, and rising cools it: the lapse of the air that moves less the
    /// column's own. The share of it in cloud cools by the moist one, and where that is the gentler warms nothing: it can't
    /// leave the column warmer than itself.
    /// </summary>
    public double SinkingWarmsKelvinPerMetre(double celsius, double surfacePascals, double cloudShare) =>
        cloudShare * Math.Max(Lapse, Moisture.MoistLapse(celsius, surfacePascals)) + (1 - cloudShare) * Moisture.DryLapse - Lapse;

    /// <summary>How much colder its foot may stand than the air under it: any colder, and the kilometre thermals mix would lie under air colder than their own adiabat reaches, and warm it.</summary>
    public double MixedKelvin => (Moisture.DryLapse - Lapse) * config.WarmsFromMetres;

    /// <summary>How much the heat of water rained out of the lowest air, kg a kg of it, warms the whole column over it.</summary>
    public double WarmthOf(double humidity, double surfacePascals, double columnCelsius, double layerMetres, double tropics) =>
        KelvinOf(Moisture.LatentHeat * humidity * (surfacePascals - Pascals(surfacePascals, columnCelsius, layerMetres)) / Moisture.Gravity, surfacePascals, columnCelsius, tropics);

    /// <summary>How much an amount of heat, J a square metre, warms all of it up to the tropopause.</summary>
    public double KelvinOf(double joules, double surfacePascals, double columnCelsius, double tropics) =>
        joules * Moisture.Gravity / (Moisture.SpecificHeat * (surfacePascals - Pascals(surfacePascals, columnCelsius, Tropopause(tropics))));

    private double Tropopause(double tropics) => config.TropopauseMetres + tropics * (config.TropicalTropopauseMetres - config.TropopauseMetres);

    public double Pascals(double surfacePascals, double columnCelsius, double metres)
    {
        var groundKelvin = Moisture.Kelvin + columnCelsius;
        var exponent = Moisture.Gravity / (Moisture.DryGasConstant * Lapse);
        var below = Math.Min(metres, config.TropopauseMetres);
        var pascals = surfacePascals * Math.Pow((groundKelvin - Lapse * below) / groundKelvin, exponent);
        if (metres <= config.TropopauseMetres) return pascals;
        var topKelvin = groundKelvin - Lapse * config.TropopauseMetres;
        return pascals * Math.Exp(-Moisture.Gravity * (metres - config.TropopauseMetres) / (Moisture.DryGasConstant * topKelvin));
    }

    /// <summary>
    /// Lifts the lowest air through the column over it, and sinks what rain cools of it through the rest.
    /// </summary>
    /// <param name="columnCelsius">The temperature at the ground the column stands on.</param>
    /// <param name="aloftKelvin">How much warmer it is than its foot would have it, its mean.</param>
    /// <param name="tropics">How far inside the tropics, with their high tropopause, it stands.</param>
    public Sounding Lift(SurfaceAir lifted, double surfacePascals, double columnCelsius, double aloftKelvin, double tropics)
    {
        var parcelCelsius = lifted.Celsius;
        var humidity = Math.Min(lifted.Humidity, Moisture.Saturation(parcelCelsius, surfacePascals));
        var step = config.StepMetres;
        var profile = Profile(columnCelsius, aloftKelvin, tropics);
        double Environment(double metres)
        {
            var at = Math.Min(metres / step, profile.Length - 1 - Rounding);
            var below = (int)at;
            return profile[below] + (profile[below + 1] - profile[below]) * (at - below);
        }

        var lcl = CondensationMetres(parcelCelsius, humidity, surfacePascals, columnCelsius);
        var lclCelsius = parcelCelsius - Moisture.DryLapse * lcl;

        double Buoyancy(double parcel, double metres) => Moisture.Gravity * (parcel - Environment(metres)) / (Moisture.Kelvin + Environment(metres));

        var (lfc, el, cape) = (double.NaN, double.NaN, 0.0);
        var (metres, parcel) = (lcl, lclCelsius);
        var last = Buoyancy(parcel, metres);
        if (last > 0) lfc = lcl;
        while (metres < config.TopMetres)
        {
            var next = (Math.Floor(metres / step + Rounding) + 1) * step;
            var risen = next - metres;
            parcel = MoistStep(parcel, metres, risen, surfacePascals, columnCelsius);
            metres = next;
            var buoyancy = Buoyancy(parcel, metres);
            if (double.IsNaN(lfc))
            {
                if (buoyancy > 0) lfc = metres;
            }
            else if (buoyancy <= 0)
            {
                el = metres;
                break;
            }
            else cape += (Math.Max(0, last) + buoyancy) / 2 * risen;
            last = buoyancy;
        }
        if (!double.IsNaN(lfc) && double.IsNaN(el)) el = config.TopMetres;

        var (wetBulb, dcape) = Sinking(lifted, surfacePascals, columnCelsius);
        var top = double.IsNaN(el) ? lcl : el;
        var freezing = Array.FindIndex(profile, celsius => celsius <= 0);
        return new Sounding(parcelCelsius, surfacePascals, lcl, lfc, el, double.IsNaN(lfc) ? 0 : cape,
            lclCelsius - Environment(lcl), Pascals(surfacePascals, columnCelsius, lcl), Pascals(surfacePascals, columnCelsius, top),
            Environment(top), Math.Max(0, freezing) * step, wetBulb, -dcape);
    }

    /// <summary>The column's temperature every step from the ground to the top.</summary>
    private double[] Profile(double columnCelsius, double aloftKelvin, double tropics)
    {
        var profile = new double[(int)(config.TopMetres / config.StepMetres) + 1];
        for (var i = 0; i < profile.Length; i++) profile[i] = CelsiusAt(i * config.StepMetres, columnCelsius, aloftKelvin, tropics);
        return profile;
    }

    /// <summary>The column's temperature at a height.</summary>
    public double CelsiusAt(double metres, double columnCelsius, double aloftKelvin, double tropics)
    {
        var tropopause = Tropopause(tropics);
        var below = Math.Min(metres, tropopause);
        var wayUp = Math.Max(0, below - config.WarmsFromMetres) / (tropopause - config.WarmsFromMetres);
        return columnCelsius - Lapse * below + aloftKelvin / MeanOfTop * wayUp;
    }

    /// <summary>How the vapour of the column over the lowest air lies, at its foot's temperature and its warmth aloft.</summary>
    public ColumnVapour VapourOver(double surfacePascals, double columnCelsius, double aloftKelvin, double layerMetres) =>
        new(this, surfacePascals, columnCelsius, aloftKelvin, layerMetres, config.TropopauseMetres);

    public double StepMetres => config.StepMetres;

    private double MoistStep(double celsius, double metres, double step, double surfacePascals, double columnCelsius)
    {
        var mid = celsius - Moisture.MoistLapse(celsius, Pascals(surfacePascals, columnCelsius, metres)) * step / 2;
        return celsius - Moisture.MoistLapse(mid, Pascals(surfacePascals, columnCelsius, metres + step / 2)) * step;
    }

    private double CondensationMetres(double parcelCelsius, double humidity, double surfacePascals, double columnCelsius)
    {
        bool Saturated(double metres) =>
            Moisture.Saturation(parcelCelsius - Moisture.DryLapse * metres, Pascals(surfacePascals, columnCelsius, metres)) <= humidity;
        if (Saturated(0)) return 0;
        double low = 0, high = config.TopMetres;
        for (var i = 0; i < LclHalvings; i++)
        {
            var middle = (low + high) / 2;
            if (Saturated(middle)) high = middle;
            else low = middle;
        }
        return high;
    }

    /// <summary>The lowest air, saturated by rain where it would condense, sinking to the ground along the moist adiabat against the rest of it.</summary>
    private (double WetBulbCelsius, double Dcape) Sinking(SurfaceAir lowest, double surfacePascals, double columnCelsius)
    {
        var lcl = CondensationMetres(lowest.Celsius, lowest.Humidity, surfacePascals, columnCelsius);
        var (metres, sinking, dcape) = (lcl, lowest.Celsius - Moisture.DryLapse * lcl, 0.0);
        while (metres > 0)
        {
            var step = Math.Min(config.StepMetres, metres);
            sinking = MoistStep(sinking, metres, -step, surfacePascals, columnCelsius);
            metres -= step;
            var mixed = lowest.Celsius - Moisture.DryLapse * metres;
            dcape += Moisture.Gravity * (sinking - mixed) / (Moisture.Kelvin + mixed) * step;
        }
        return (sinking, dcape);
    }
}

/// <summary>
/// The vapour of the column over the lowest air, as it lies with height: by the relative humidity Manabe and Wetherald
/// (1967) took from Möller's climatology, falling with pressure as (p / p_s − 0.02) / 0.98, over the column's own
/// temperature, scaled to all it holds, up to the standard tropopause, above which next to none lies. A height whose
/// share comes to saturation holds no more, and what more the column holds lies above it, so the column fills from the
/// ground up; it holds no more than all of it saturated, and the rest rains. Amounts are kg a kg of the lowest air.
/// </summary>
public sealed class ColumnVapour
{
    private const double StepMetres = 500;
    private const double ShapeTop = 0.02;

    private readonly Column column;
    private readonly double surfacePascals, columnCelsius, aloftKelvin, layerMetres, layerPascals;

    /// <summary>Each step's relative humidity by the shape, and the vapour it holds saturated over the lowest air's mass, from the ground up.</summary>
    private readonly (double Shape, double Saturated)[] steps;

    internal ColumnVapour(Column column, double surfacePascals, double columnCelsius, double aloftKelvin, double layerMetres, double topMetres)
    {
        (this.column, this.surfacePascals, this.columnCelsius, this.aloftKelvin, this.layerMetres, TopMetres) = (column, surfacePascals, columnCelsius, aloftKelvin, layerMetres, topMetres);
        var below = PascalsAt(layerMetres);
        layerPascals = surfacePascals - below;
        var list = new List<(double, double)>();
        for (var metres = layerMetres + StepMetres; metres <= topMetres + StepMetres / 2; metres += StepMetres)
        {
            var above = PascalsAt(metres);
            var middle = metres - StepMetres / 2;
            list.Add((Shape(PascalsAt(middle)), Moisture.Saturation(CelsiusAt(middle), PascalsAt(middle)) * (below - above) / layerPascals));
            below = above;
        }
        steps = [.. list];
        Holds = steps.Sum(step => step.Saturated);
    }

    /// <summary>The most vapour it can hold: all of it saturated.</summary>
    public double Holds { get; }

    /// <summary>Its relative humidity at a height when it holds so much.</summary>
    public double HumidityAt(double metres, double held) => Math.Min(1, Scale(held) * Shape(PascalsAt(metres)));

    /// <summary>Its vapour at a height, kg/kg there, when it holds so much.</summary>
    public double At(double metres, double held) => HumidityAt(metres, held) * Moisture.Saturation(CelsiusAt(metres), PascalsAt(metres));

    /// <summary>The column's temperature at a height.</summary>
    public double CelsiusAt(double metres) => column.CelsiusAt(metres, columnCelsius, aloftKelvin, 0);

    public double PascalsAt(double metres) => column.Pascals(surfacePascals, columnCelsius, metres);

    /// <summary>Its top: the standard tropopause.</summary>
    public double TopMetres { get; }

    /// <summary>Its vapour just above the lowest air.</summary>
    public double JustAbove(double held) => At(layerMetres, held);

    /// <summary>How deep its vapour would stand at the density it has just above the lowest air: the depth sinking air empties of it by a share a metre.</summary>
    public double DepthMetres(double held) => held > 0 && JustAbove(held) > 0 ? held * layerPascals / (Moisture.Gravity * Density(layerMetres) * JustAbove(held)) : StepMetres;

    /// <summary>The scale on the shape that lays out so much: the shape falls with height, so the steps saturate from the ground up, and the scale is the one at which the steps saturated so far and the rest at their shares hold it.</summary>
    private double Scale(double held)
    {
        held = Math.Min(held, Holds);
        var (saturated, unsaturatedShaped) = (0.0, steps.Sum(step => step.Shape * step.Saturated));
        foreach (var (shape, holds) in steps)
        {
            if (shape <= 0) break;
            var scale = (held - saturated) / unsaturatedShaped;
            if (scale * shape <= 1) return scale;
            saturated += holds;
            unsaturatedShaped -= shape * holds;
        }
        return unsaturatedShaped > 0 ? (held - saturated) / unsaturatedShaped : 1 / steps.Where(step => step.Shape > 0).Min(step => step.Shape);
    }

    private double Density(double metres) => PascalsAt(metres) / (Moisture.DryGasConstant * (Moisture.Kelvin + CelsiusAt(metres)));

    private double Shape(double pascals) => Math.Max(0, (pascals / surfacePascals - ShapeTop) / (1 - ShapeTop));
}
