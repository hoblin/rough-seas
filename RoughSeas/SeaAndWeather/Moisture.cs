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

    /// <summary>The heat vapour gives up depositing as ice, J/kg: the latent heats of condensation and of fusion, 3.34 × 10⁵.</summary>
    public const double SublimationHeat = 2.835e6;

    /// <summary>The heat of the phase water condenses to at a temperature: as droplets above freezing, as ice below, as clouds form (Wood and Field 2000).</summary>
    public static double CloudHeat(double celsius) => celsius >= 0 ? LatentHeat : SublimationHeat;

    private const double BoltonPascals = 611.2;
    private const double BoltonSlope = 17.67;
    private const double BoltonCelsius = 243.5;
    /// <summary>How much lighter water vapour is than dry air, by its molecules' weight.</summary>
    private const double VapourToDryAir = 0.622;

    /// <summary>How much higher air condenses for each kelvin its dew point lies below its temperature (Lawrence 2005).</summary>
    private const double MetresPerDewPointKelvin = 125;

    /// <summary>The dry adiabatic lapse rate, g / c_p, K/m.</summary>
    public const double DryLapse = Gravity / SpecificHeat;

    /// <summary>The specific humidity of saturated air, kg/kg, from Bolton's (1980) vapour pressure over water.</summary>
    public static double Saturation(double celsius, double pascals)
    {
        var vapour = BoltonPascals * Math.Exp(BoltonSlope * celsius / (celsius + BoltonCelsius));
        return VapourToDryAir * vapour / (pascals - (1 - VapourToDryAir) * vapour);
    }

    /// <summary>
    /// The specific humidity of saturated air as clouds form in it: over water above freezing and over ice below it, as
    /// Wood and Field (2000) measured cloud against it; over ice by Buck (1981), 611.15 exp(22.452 T / (272.55 + T)) Pa.
    /// </summary>
    public static double CloudSaturation(double celsius, double pascals)
    {
        if (celsius >= 0) return Saturation(celsius, pascals);
        var vapour = BuckIcePascals * Math.Exp(BuckIceSlope * celsius / (celsius + BuckIceCelsius));
        return VapourToDryAir * vapour / (pascals - (1 - VapourToDryAir) * vapour);
    }

    private const double BuckIcePascals = 611.15;
    private const double BuckIceSlope = 22.452;
    private const double BuckIceCelsius = 272.55;

    /// <summary>The vapour's share of the air's pressure.</summary>
    public static double VapourPascals(double humidity, double pascals) => humidity * pascals / (VapourToDryAir + (1 - VapourToDryAir) * humidity);

    /// <summary>How high air must be lifted to condense.</summary>
    public static double CloudBaseMetres(double celsius, double humidity, double pascals)
    {
        if (humidity <= 0) return double.PositiveInfinity;
        var logarithm = Math.Log(VapourPascals(humidity, pascals) / BoltonPascals);
        var dewPoint = BoltonCelsius * logarithm / (BoltonSlope - logarithm);
        return Math.Max(0, MetresPerDewPointKelvin * (celsius - dewPoint));
    }

    /// <summary>How much more vapour saturated air holds for a kelvin more.</summary>
    public static double SaturationPerKelvin(double celsius, double pascals)
    {
        const double halfKelvin = 0.5;
        return Saturation(celsius + halfKelvin, pascals) - Saturation(celsius - halfKelvin, pascals);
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
