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
/// <param name="LclExcessKelvin">How much warmer than the column it is at its cloud base.</param>
/// <param name="WetBulbCelsius">The lowest air's wet-bulb temperature: what rain-cooled air sinking through it reaches the ground at.</param>
/// <param name="Dcape">The buoyancy of that sinking air summed from the cloud base to the ground, as a positive number.</param>
public readonly record struct Sounding(
    double ParcelCelsius,
    double SurfacePascals,
    double LclMetres,
    double LfcMetres,
    double ElMetres,
    double Cape,
    double LclExcessKelvin,
    double LclPascals,
    double ElPascals,
    double TopCelsius,
    double FreezingMetres,
    double WetBulbCelsius,
    double Dcape)
{
    public bool Deep => Cape > 0 && ElMetres > LfcMetres;

    /// <summary>The temperature at its cloud's base.</summary>
    public double BaseCelsius => ParcelCelsius - Moisture.DryLapse * LclMetres;

    /// <summary>The vapour its cloud condenses out of air of this humidity from its base to its top, kg/kg.</summary>
    public double Condensed(double humidity) => Math.Max(0, humidity - Moisture.Saturation(TopCelsius, ElPascals));

    /// <summary>The water its cloud holds over a square metre: an adiabatic cloud's, half what its rising air condenses from its base to its top.</summary>
    public double CloudKgPerSquareMetre(double humidity) => Condensed(humidity) * (LclPascals - ElPascals) / Moisture.Gravity / 2;
}

/// <param name="Humidity">Specific humidity, kg/kg.</param>
public readonly record struct SurfaceAir(double Celsius, double Humidity);

public class SoundingConfig
{
    public double LapseKelvinPerKm;
    public double TropopauseMetres;
    public double TropicalTropopauseMetres;
    public double StepMetres;
    public double TopMetres;
    public double WarmsFromMetres;
}
