using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The column a parcel rises through. Outside the tropics it cools at the standard lapse rate up to the tropopause and
/// holds its temperature above; inside the Hadley cell convection holds the free troposphere on the reversible adiabat of
/// the air that convects there, the sea's, up to the tropical tropopause (Emanuel, Neelin and Bretherton 1994), the same over
/// every place, since the tropics' upper air keeps no contrast; across the cell's edge the two blend by its
/// share of the tropics.
/// </summary>
public class Column(SoundingConfig config)
{
    private const int LclHalvings = 30;

    private double Lapse => config.LapseKelvinPerKm / 1000;

    /// <summary>How much a metre of sinking warms the column: the dry adiabat's lapse less its own.</summary>
    public double SinkingWarmsKelvinPerMetre => Moisture.DryLapse - Lapse;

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
    /// Lifts surface air through the column over it, and sinks its rain-cooled air through the lowest air round it.
    /// </summary>
    /// <param name="lowest">The air mixed through the lowest kilometre, which a downdraft falls through.</param>
    /// <param name="columnCelsius">The temperature at the ground the column outside the tropics stands on.</param>
    /// <param name="tropical">The air whose moist adiabat the tropics' column follows.</param>
    /// <param name="tropics">The share of the tropics' column in this one.</param>
    public Sounding Lift(SurfaceAir lifted, SurfaceAir lowest, double surfacePascals, double columnCelsius, SurfaceAir tropical, double tropics)
    {
        var parcelCelsius = lifted.Celsius;
        var humidity = Math.Min(lifted.Humidity, Moisture.Saturation(parcelCelsius, surfacePascals));
        var step = config.StepMetres;
        var profile = Profile(surfacePascals, columnCelsius, tropical, tropics);
        double Environment(double metres)
        {
            var at = Math.Min(metres / step, profile.Length - 1.000001);
            var below = (int)at;
            return profile[below] + (profile[below + 1] - profile[below]) * (at - below);
        }

        var lcl = CondensationMetres(parcelCelsius, humidity, surfacePascals, columnCelsius);
        var lclCelsius = parcelCelsius - Moisture.DryLapse * lcl;

        double Buoyancy(double parcel, double metres) => Moisture.Gravity * (parcel - Environment(metres)) / (Moisture.Kelvin + Environment(metres));

        var (cin, below) = (0.0, Buoyancy(parcelCelsius, 0));
        for (var z = step; z < lcl; z += step)
        {
            var here = Buoyancy(parcelCelsius - Moisture.DryLapse * z, z);
            cin += Math.Min(0, (below + here) / 2) * step;
            below = here;
        }

        var (lfc, el, cape) = (double.NaN, double.NaN, 0.0);
        var (metres, parcel) = (lcl, lclCelsius);
        var last = Buoyancy(parcel, metres);
        if (last > 0) lfc = lcl;
        while (metres < config.TopMetres)
        {
            var next = (Math.Floor(metres / step + 1e-9) + 1) * step;
            var risen = next - metres;
            parcel = MoistStep(parcel, metres, risen, surfacePascals, columnCelsius);
            metres = next;
            var buoyancy = Buoyancy(parcel, metres);
            if (double.IsNaN(lfc))
            {
                if (buoyancy > 0) lfc = metres;
                else cin += Math.Min(0, (last + buoyancy) / 2) * risen;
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

        var (wetBulb, dcape) = Sinking(lowest, surfacePascals, columnCelsius);
        var top = double.IsNaN(el) ? lcl : el;
        var freezing = Array.FindIndex(profile, celsius => celsius <= 0);
        return new Sounding(parcelCelsius, surfacePascals, lcl, lfc, el, double.IsNaN(lfc) ? 0 : cape, -cin,
            lclCelsius - Environment(lcl), Pascals(surfacePascals, columnCelsius, lcl), Pascals(surfacePascals, columnCelsius, top),
            Environment(top), Math.Max(0, freezing) * step, wetBulb, -dcape);
    }

    /// <summary>The column's temperature every step from the ground to the top.</summary>
    private double[] Profile(double surfacePascals, double columnCelsius, SurfaceAir tropical, double tropics)
    {
        var step = config.StepMetres;
        var profile = new double[(int)(config.TopMetres / step) + 1];
        for (var i = 0; i < profile.Length; i++)
        {
            var metres = i * step;
            var standard = columnCelsius - Lapse * Math.Min(metres, config.TropopauseMetres);
            profile[i] = standard;
        }
        if (tropics <= 0) return profile;
        var warm = Tropical(surfacePascals, tropical);
        for (var i = 0; i < profile.Length; i++) profile[i] += tropics * (warm[i] - profile[i]);
        return profile;
    }

    /// <summary>
    /// The temperature of air as heavy as the convecting air rising with all its water, which the tropics' column is nearly
    /// neutral to (Xu and Emanuel 1989): that air's reversible adiabat, less the weight of the cloud water it carries.
    /// </summary>
    private double[] Tropical(double surfacePascals, SurfaceAir convecting)
    {
        var step = config.StepMetres;
        var profile = new double[(int)(config.TopMetres / step) + 1];
        var lcl = CondensationMetres(convecting.Celsius, convecting.Humidity, surfacePascals, convecting.Celsius);
        var total = convecting.Humidity / (1 - convecting.Humidity);
        var kelvin = Moisture.Kelvin + convecting.Celsius - Moisture.DryLapse * lcl;
        var entropy = Moisture.SaturatedEntropy(kelvin, total, Pascals(surfacePascals, convecting.Celsius, lcl));
        for (var i = 0; i < profile.Length; i++)
        {
            var metres = Math.Min(i * step, config.TropicalTropopauseMetres);
            if (metres <= lcl)
            {
                profile[i] = convecting.Celsius - Moisture.DryLapse * metres;
                continue;
            }
            var pascals = Pascals(surfacePascals, convecting.Celsius, metres);
            kelvin = Moisture.ReversibleKelvin(entropy, total, pascals, kelvin);
            profile[i] = kelvin / (1 + total - Moisture.SaturatedRatio(kelvin, pascals)) - Moisture.Kelvin;
        }
        return profile;
    }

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
