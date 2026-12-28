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

    /// <summary>The dry adiabatic lapse rate, g / c_p, K/m.</summary>
    public const double DryLapse = Gravity / SpecificHeat;

    /// <summary>The specific humidity of saturated air, kg/kg, from Bolton's (1980) vapour pressure over water.</summary>
    public static double Saturation(double celsius, double pascals)
    {
        var vapour = BoltonPascals * Math.Exp(BoltonSlope * celsius / (celsius + BoltonCelsius));
        return VapourToDryAir * vapour / (pascals - (1 - VapourToDryAir) * vapour);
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
