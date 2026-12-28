using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>The game's swing of the day at a moment, K over the hour it passes nought: here, and over ground without rain, whose days swing the widest.</summary>
public readonly record struct DaySwing(double Celsius, double DryGroundCelsius);

/// <summary>What the day has given the lowest air over land: warmth, K, and the vapour of the ground's water, kg/kg.</summary>
public readonly record struct DaysHeat(double Celsius, double Vapour);

public class EvaporationLaw
{
    public double PriestleyTaylor;
    public double NetShareOfSun;
    public double DrySwingCelsius;
}

/// <summary>
/// Shares the day's heat between the air's warmth and the ground's water. What the game's day lacks over wet ground of
/// the dry ground's swing evaporated water, c_p ΔT = L Δq, no more than the day's sun can evaporate from ground this wet
/// and this warm: α w s / (s + c_p / L) of its net energy, s how fast saturated air takes up vapour as it warms (Priestley
/// and Taylor 1972).
/// </summary>
public class Evaporation(AirConfig air)
{
    private const double SecondsPerDay = 86400;

    public DaysHeat Of(DaySwing day, double airCelsius, double wetness, double sunWattsPerSquareMetre)
    {
        var law = air.Evaporation;
        var sunKelvin = law.NetShareOfSun * sunWattsPerSquareMetre * SecondsPerDay / (air.AirDensity * Moisture.SpecificHeat * air.BoundaryLayerMetres);
        var soFar = day.DryGroundCelsius / law.DrySwingCelsius;
        var most = law.PriestleyTaylor * wetness * LatentShare(airCelsius) * sunKelvin * soFar;
        return new DaysHeat(day.Celsius, Math.Max(0, Math.Min(day.DryGroundCelsius - day.Celsius, most)) * Moisture.SpecificHeat / Moisture.LatentHeat);
    }

    private double LatentShare(double celsius)
    {
        var slope = Moisture.Saturation(celsius + 0.5, air.SurfacePascals) - Moisture.Saturation(celsius - 0.5, air.SurfacePascals);
        return slope / (slope + Moisture.SpecificHeat / Moisture.LatentHeat);
    }
}
