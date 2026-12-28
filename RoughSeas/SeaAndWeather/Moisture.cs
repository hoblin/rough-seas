using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>Water vapour in air: how much it holds at saturation, and how it condenses as air rises.</summary>
public static class Moisture
{
    public const double Kelvin = 273.15;
    public const double Gravity = 9.81;
    public const double DryGasConstant = 287.04;
    public const double SpecificHeat = 1004.0;
    public const double LatentHeat = 2.501e6;

    private const double BoltonPascals = 611.2;
    private const double BoltonSlope = 17.67;
    private const double BoltonCelsius = 243.5;
    private const double VapourToDryAir = 0.622;
    private const double WaterHeat = 4190.0;
    private const double VapourHeat = 1870.0;

    /// <summary>The dry adiabatic lapse rate, g / c_p, K/m.</summary>
    public const double DryLapse = Gravity / SpecificHeat;

    /// <summary>The specific humidity of saturated air, kg/kg, from Bolton's (1980) vapour pressure over water.</summary>
    public static double Saturation(double celsius, double pascals)
    {
        var vapour = BoltonPascals * Math.Exp(BoltonSlope * celsius / (celsius + BoltonCelsius));
        return VapourToDryAir * vapour / (pascals - (1 - VapourToDryAir) * vapour);
    }

    /// <summary>
    /// The temperature a saturated parcel that keeps all its water has at a pressure, K, by its entropy (c_p + r_t c_l) ln T −
    /// R ln p_d + L r / T, which reversible ascent conserves (AMS Glossary, equivalent potential temperature; Emanuel 1994),
    /// found from a guess near it.
    /// </summary>
    /// <param name="total">Its vapour and cloud water together, kg a kg of dry air.</param>
    public static double ReversibleKelvin(double entropy, double total, double pascals, double guessKelvin)
    {
        var kelvin = guessKelvin;
        for (var i = 0; i < 3; i++)
        {
            var ratio = SaturatedRatio(kelvin, pascals);
            var slope = (SpecificHeat + total * WaterHeat + LatentHeat * LatentHeat * ratio * VapourToDryAir / (DryGasConstant * kelvin * kelvin)) / kelvin;
            kelvin -= (SaturatedEntropy(kelvin, total, pascals) - entropy) / slope;
        }
        return kelvin;
    }

    public static double SaturatedEntropy(double kelvin, double total, double pascals)
    {
        var ratio = SaturatedRatio(kelvin, pascals);
        var dryPascals = pascals * VapourToDryAir / (VapourToDryAir + ratio);
        var latent = LatentHeat - (WaterHeat - VapourHeat) * (kelvin - Kelvin);
        return (SpecificHeat + total * WaterHeat) * Math.Log(kelvin) - DryGasConstant * Math.Log(dryPascals) + latent * ratio / kelvin;
    }

    /// <summary>The vapour saturated air holds, kg a kg of dry air.</summary>
    public static double SaturatedRatio(double kelvin, double pascals)
    {
        var humidity = Saturation(kelvin - Kelvin, pascals);
        return humidity / (1 - humidity);
    }

    /// <summary>
    /// How fast saturated air cools as it rises, K/m, the pseudo-adiabatic lapse rate
    /// g (1 + L r / (R T)) / (c_p + L² r ε / (R T²)) (AMS Glossary, moist-adiabatic lapse rate).
    /// </summary>
    public static double MoistLapse(double celsius, double pascals)
    {
        var kelvin = Kelvin + celsius;
        var saturated = Saturation(celsius, pascals);
        return Gravity * (1 + LatentHeat * saturated / (DryGasConstant * kelvin))
            / (SpecificHeat + LatentHeat * LatentHeat * saturated * VapourToDryAir / (DryGasConstant * kelvin * kelvin));
    }
}
