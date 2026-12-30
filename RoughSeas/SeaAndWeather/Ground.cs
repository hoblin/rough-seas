using System;
using RoughSeas.Climate;

namespace RoughSeas.SeaAndWeather;

public class GroundLaw
{
    public double PriestleyTaylor;
    public double NetShareOfSun;
    public double HeldShare;
}

/// <summary>
/// The land under the air. By day it warms the air by the game's own swing of the day, once it is warmer than the air
/// over it, and evaporates its water by the sun's energy (Priestley and Taylor 1972); what heat it held back it spends
/// in the dark. Air crossing it takes on its climate over a long way.
/// </summary>
/// <param name="dayKelvin">How much warmer than its day's mean the ground is at a place and moment.</param>
public class Ground(AirConfig config, Func<double, double, double, double> dayKelvin, Func<double, double, Sunshine> sun)
{
    private const double MetresPerKm = 1000;

    /// <summary>How far back to look for the day's warmest ground: from sunset to mid-afternoon.</summary>
    private const int DaysWarmingHours = 6;

    /// <summary>The share of the way to the land's own climate the air goes over a stretch.</summary>
    public double Share(in AirStep step) =>
        1 - Math.Exp(-(1 - step.Under.SeaShare) * config.Gusty(step.Mps) * step.Seconds / (config.LandMixingKm * MetresPerKm));

    public void Meet(LowerAir air, in AirStep step, double kilograms)
    {
        var land = 1 - step.Under.SeaShare;
        if (land <= 0) return;
        air.Follow(step.Under.LandCelsius, Share(step));
        air.Stir(dayKelvin(step.X, step.Z, step.Hours), land);
        air.Moisten(Math.Min(land * Evaporates(step, air, kilograms), Math.Max(0, Moisture.Saturation(air.WarmCelsius, step.SurfacePascals > 0 ? step.SurfacePascals : config.SurfacePascals) - air.Humidity)));
    }

    /// <summary>Whether thermals rise from it through all of the air: while the sun gives it more than it loses, from when it has grown as warm that day as the air is.</summary>
    public bool Stirs(in AirState air, double x, double z, double hours) =>
        NetWatts(sun(z, hours).Watts, air.WarmCelsius, air.Humidity) > 0 && WarmestLately(x, z, hours) >= air.DayKelvin;

    private double WarmestLately(double x, double z, double hours)
    {
        var warmest = dayKelvin(x, z, hours);
        for (var ago = 1; ago <= DaysWarmingHours; ago++) warmest = Math.Max(warmest, dayKelvin(x, z, hours - ago));
        return warmest;
    }

    private double Evaporates(in AirStep step, LowerAir air, double kilograms)
    {
        var law = config.Ground;
        var slope = Moisture.SaturationPerKelvin(air.WarmCelsius, config.SurfacePascals);
        var shareSpentOnWater = Math.Min(1, law.PriestleyTaylor * step.Under.Wetness * slope / (slope + Moisture.SpecificHeat / Moisture.LatentHeat));
        var joules = shareSpentOnWater * SpendsWatts(sun(step.Z, step.Hours), air) * step.Seconds;
        return joules <= 0 ? 0 : kilograms > 0 ? joules / (Moisture.LatentHeat * kilograms) : double.PositiveInfinity;
    }

    /// <summary>The power it passes on: by day all but what it holds back, in the dark what it held, spread over the night.</summary>
    private double SpendsWatts(Sunshine here, LowerAir air)
    {
        var held = config.Ground.HeldShare;
        double Net(double watts) => NetWatts(watts, air.WarmCelsius, air.Humidity);
        if (here.Watts > 0) return (1 - held) * Net(here.Watts);
        return here.DarkShare > 0 ? held * Net(here.MeanWatts) / here.DarkShare : 0;
    }

    /// <summary>What the sun gives it beyond what it radiates to a clear sky, σ T⁴ (0.34 − 0.14 √e), e the vapour's pressure in kPa (FAO Paper 56, eq. 39).</summary>
    private double NetWatts(double sunWatts, double celsius, double humidity)
    {
        const double stefanBoltzmann = 5.67e-8, dryEmissivity = 0.34, vapourEmissivity = 0.14, pascalsPerKilopascal = 1000;
        var kiloPascals = Moisture.VapourPascals(humidity, config.SurfacePascals) / pascalsPerKilopascal;
        var loses = stefanBoltzmann * Math.Pow(Moisture.Kelvin + celsius, 4) * Math.Max(0, dryEmissivity - vapourEmissivity * Math.Sqrt(kiloPascals));
        return Math.Max(0, config.Ground.NetShareOfSun * sunWatts - loses);
    }
}
