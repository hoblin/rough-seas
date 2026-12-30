using System;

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

    /// <summary>How much colder its foot may stand than the air under it, mixed up to a height: any colder, and that air would lie under air colder than its own adiabat reaches, and warm it.</summary>
    public double MixedKelvin(double metres) => (Moisture.DryLapse - Lapse) * metres;

    public double WarmsFromMetres => config.WarmsFromMetres;

    /// <summary>The height of a pressure in the standard column over air of a temperature: the inverse of <see cref="Pascals"/>.</summary>
    public double MetresAt(double pascals, double surfacePascals, double columnCelsius)
    {
        var groundKelvin = Moisture.Kelvin + columnCelsius;
        var exponent = Moisture.DryGasConstant * Lapse / Moisture.Gravity;
        var metres = groundKelvin / Lapse * (1 - Math.Pow(pascals / surfacePascals, exponent));
        if (metres <= config.TropopauseMetres) return metres;
        var topKelvin = groundKelvin - Lapse * config.TropopauseMetres;
        return config.TropopauseMetres + Moisture.DryGasConstant * topKelvin / Moisture.Gravity * Math.Log(Pascals(surfacePascals, columnCelsius, config.TropopauseMetres) / pascals);
    }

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
    public Sounding Lift(SurfaceAir lifted, IColumnAir over)
    {
        var surfacePascals = over.SurfacePascals;
        var parcelCelsius = lifted.Celsius;
        var humidity = Math.Min(lifted.Humidity, Moisture.Saturation(parcelCelsius, surfacePascals));
        var step = config.StepMetres;
        var profile = new double[(int)(config.TopMetres / step) + 1];
        for (var i = 0; i < profile.Length; i++) profile[i] = over.CelsiusAt(i * step);
        double Environment(double metres)
        {
            var at = Math.Min(metres / step, profile.Length - 1 - Rounding);
            var below = (int)at;
            return profile[below] + (profile[below + 1] - profile[below]) * (at - below);
        }

        var lcl = CondensationMetres(parcelCelsius, humidity, over);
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
            parcel = MoistStep(parcel, metres, risen, over);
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

        var (wetBulb, dcape) = Sinking(lifted, over);
        var top = double.IsNaN(el) ? lcl : el;
        var freezing = Array.FindIndex(profile, celsius => celsius <= 0);
        return new Sounding(parcelCelsius, surfacePascals, lcl, lfc, el, double.IsNaN(lfc) ? 0 : cape,
            lclCelsius - Environment(lcl), over.PascalsAt(lcl), over.PascalsAt(top), Environment(top), Math.Max(0, freezing) * step, wetBulb, -dcape);
    }

    /// <summary>The column's temperature at a height.</summary>
    public double CelsiusAt(double metres, double columnCelsius, double aloftKelvin, double tropics)
    {
        var tropopause = Tropopause(tropics);
        var below = Math.Min(metres, tropopause);
        var wayUp = Math.Max(0, below - config.WarmsFromMetres) / (tropopause - config.WarmsFromMetres);
        return columnCelsius - Lapse * below + aloftKelvin / MeanOfTop * wayUp;
    }

    public double StepMetres => config.StepMetres;

    public double TropopauseMetres => config.TropopauseMetres;

    private static double MoistStep(double celsius, double metres, double step, IColumnAir over)
    {
        var mid = celsius - Moisture.MoistLapse(celsius, over.PascalsAt(metres)) * step / 2;
        return celsius - Moisture.MoistLapse(mid, over.PascalsAt(metres + step / 2)) * step;
    }

    private double CondensationMetres(double parcelCelsius, double humidity, IColumnAir over)
    {
        bool Saturated(double metres) => Moisture.Saturation(parcelCelsius - Moisture.DryLapse * metres, over.PascalsAt(metres)) <= humidity;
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
    private (double WetBulbCelsius, double Dcape) Sinking(SurfaceAir lowest, IColumnAir over)
    {
        var lcl = CondensationMetres(lowest.Celsius, lowest.Humidity, over);
        var (metres, sinking, dcape) = (lcl, lowest.Celsius - Moisture.DryLapse * lcl, 0.0);
        while (metres > 0)
        {
            var step = Math.Min(config.StepMetres, metres);
            sinking = MoistStep(sinking, metres, -step, over);
            metres -= step;
            var mixed = lowest.Celsius - Moisture.DryLapse * metres;
            dcape += Moisture.Gravity * (sinking - mixed) / (Moisture.Kelvin + mixed) * step;
        }
        return (sinking, dcape);
    }
}
