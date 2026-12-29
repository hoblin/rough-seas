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
public class Ground(AirConfig config, Func<double, double, double, double> dayKelvin, Func<double, double, Sunshine> sun, double hoursPerDay)
{
    private const double MetresPerKm = 1000;

    /// <summary>The share of the way to the land's own climate the air goes over a stretch.</summary>
    public double Share(in AirStep step) =>
        1 - Math.Exp(-(1 - step.Under.SeaShare) * config.Gusty(step.Mps) * step.Seconds / (config.LandMixingKm * MetresPerKm));

    public void Meet(Air air, in AirStep step)
    {
        var land = 1 - step.Under.SeaShare;
        if (land <= 0) return;
        air.Follow(step.Under.LandCelsius, Share(step));
        air.Stir(dayKelvin(step.X, step.Z, step.Hours), land);
        air.Moisten(land * Evaporates(step, air.WarmCelsius));
    }

    /// <summary>Whether thermals rise from it through all of the air: under the sun, once it has grown as warm as that air.</summary>
    public bool Stirs(in AirState air, double x, double z, double hours) =>
        sun(z, hours).Watts > 0 && (AfterNoon(hours) || dayKelvin(x, z, hours) >= air.DayKelvin);

    private bool AfterNoon(double hours) => hours % hoursPerDay > hoursPerDay / 2;

    private double Evaporates(in AirStep step, double celsius)
    {
        var law = config.Ground;
        var slope = Moisture.SaturationPerKelvin(celsius, config.SurfacePascals);
        var shareSpentOnWater = Math.Min(1, law.PriestleyTaylor * step.Under.Wetness * slope / (slope + Moisture.SpecificHeat / Moisture.LatentHeat));
        var joules = shareSpentOnWater * law.NetShareOfSun * SpendsWatts(sun(step.Z, step.Hours)) * step.Seconds;
        return joules / (Moisture.LatentHeat * config.AirDensity * config.BoundaryLayerMetres);
    }

    /// <summary>The sun's power it passes on: by day all but what it holds back, in the dark what it held, spread over the night.</summary>
    private double SpendsWatts(Sunshine here)
    {
        var held = config.Ground.HeldShare;
        if (here.Watts > 0) return (1 - held) * here.Watts;
        return here.DarkShare > 0 ? held * here.MeanWatts / here.DarkShare : 0;
    }
}
