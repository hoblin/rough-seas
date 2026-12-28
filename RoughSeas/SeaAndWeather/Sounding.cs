using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What a parcel of surface air does when lifted through the column above it, as a forecaster reads it off a sounding.
/// Heights are metres above the ground, energies J/kg.
/// </summary>
/// <param name="LclMetres">Where the parcel, lifted dry, condenses: its cloud's base.</param>
/// <param name="LfcMetres">Where it first turns warmer than the column and rises on its own; NaN if it never does.</param>
/// <param name="ElMetres">Where it turns colder again: its cloud's top; NaN if it never rises on its own.</param>
/// <param name="Cape">Its buoyancy summed from the LFC to the EL.</param>
/// <param name="Cin">The buoyancy against it below the LFC, as a positive number.</param>
/// <param name="LclExcessKelvin">How much warmer than the column it is at its cloud base.</param>
/// <param name="WetBulbCelsius">The surface air's wet-bulb temperature: what saturated air sinking from the cloud base reaches the ground at.</param>
/// <param name="Dcape">The buoyancy of that sinking air summed from the cloud base to the ground, as a positive number.</param>
public readonly record struct Sounding(
    double ParcelCelsius,
    double SurfacePascals,
    double LclMetres,
    double LfcMetres,
    double ElMetres,
    double Cape,
    double Cin,
    double LclExcessKelvin,
    double LclPascals,
    double ElPascals,
    double TopCelsius,
    double FreezingMetres,
    double WetBulbCelsius,
    double Dcape)
{
    public bool Deep => Cape > 0 && ElMetres > LfcMetres;

    /// <summary>How much colder than the surface air the sinking air reaches the ground.</summary>
    public double DowndraftKelvin => Math.Max(0, ParcelCelsius - WetBulbCelsius);
}

public class SoundingConfig
{
    public double LapseKelvinPerKm;
    public double TropopauseMetres;
    public double StepMetres;
    public double TopMetres;
}

/// <summary>The column a parcel rises through: the air's own temperature at the ground, cooling at the standard lapse rate up to the tropopause and constant above it.</summary>
public class Column(SoundingConfig config)
{
    private const int LclHalvings = 30;

    private double Lapse => config.LapseKelvinPerKm / 1000;

    public double Celsius(double columnCelsius, double metres) => columnCelsius - Lapse * Math.Min(metres, config.TropopauseMetres);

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

    /// <summary>Lifts surface air of a temperature and specific humidity through a column whose air at the ground has another temperature.</summary>
    public Sounding Lift(double parcelCelsius, double humidity, double surfacePascals, double columnCelsius)
    {
        humidity = Math.Min(humidity, Moisture.Saturation(parcelCelsius, surfacePascals));
        var lcl = CondensationMetres(parcelCelsius, humidity, surfacePascals, columnCelsius);
        var lclCelsius = parcelCelsius - Moisture.DryLapse * lcl;
        var step = config.StepMetres;

        double Buoyancy(double parcel, double metres) =>
            Moisture.Gravity * (parcel - Celsius(columnCelsius, metres)) / (Moisture.Kelvin + Celsius(columnCelsius, metres));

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
            var mid = parcel - Moisture.MoistLapse(parcel, Pascals(surfacePascals, columnCelsius, metres)) * step / 2;
            parcel -= Moisture.MoistLapse(mid, Pascals(surfacePascals, columnCelsius, metres + step / 2)) * step;
            metres += step;
            var buoyancy = Buoyancy(parcel, metres);
            if (double.IsNaN(lfc))
            {
                if (buoyancy > 0) lfc = metres;
                else cin += Math.Min(0, (last + buoyancy) / 2) * step;
            }
            else if (buoyancy <= 0)
            {
                el = metres;
                break;
            }
            else cape += (Math.Max(0, last) + buoyancy) / 2 * step;
            last = buoyancy;
        }
        if (!double.IsNaN(lfc) && double.IsNaN(el)) el = config.TopMetres;

        var (wetBulb, dcape) = Sinking(lclCelsius, lcl, parcelCelsius, surfacePascals, columnCelsius);
        var top = double.IsNaN(el) ? lcl : el;
        return new Sounding(parcelCelsius, surfacePascals, lcl, lfc, el, double.IsNaN(lfc) ? 0 : cape, -cin,
            lclCelsius - Celsius(columnCelsius, lcl), Pascals(surfacePascals, columnCelsius, lcl), Pascals(surfacePascals, columnCelsius, top),
            Celsius(columnCelsius, top), columnCelsius > 0 ? Math.Min(columnCelsius / Lapse, config.TropopauseMetres) : 0, wetBulb, -dcape);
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

    /// <summary>Saturated air sinking from the cloud base along the moist adiabat, against the mixed layer the surface air rose through.</summary>
    private (double WetBulbCelsius, double Dcape) Sinking(double lclCelsius, double lcl, double parcelCelsius, double surfacePascals, double columnCelsius)
    {
        var (metres, sinking, dcape) = (lcl, lclCelsius, 0.0);
        while (metres > 0)
        {
            var step = Math.Min(config.StepMetres, metres);
            var mid = sinking + Moisture.MoistLapse(sinking, Pascals(surfacePascals, columnCelsius, metres)) * step / 2;
            sinking += Moisture.MoistLapse(mid, Pascals(surfacePascals, columnCelsius, metres - step / 2)) * step;
            metres -= step;
            var mixed = parcelCelsius - Moisture.DryLapse * metres;
            dcape += Moisture.Gravity * (sinking - mixed) / (Moisture.Kelvin + mixed) * step;
        }
        return (sinking, dcape);
    }
}
