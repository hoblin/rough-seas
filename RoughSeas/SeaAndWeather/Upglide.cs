using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The wind of a passing low or high carries air across the climate's warm and cold: toward colder air it rises along the
/// sloping isentropes, toward warmer air it sinks, and the troposphere's radiative cooling sinks it all:
/// w = g (Q − V·∇θ) / (θ N²), from the thermodynamic equation (Holton and Hakim, An Introduction to Dynamic Meteorology).
/// The steady wind lifts nothing: the climate's temperature is what stands under it, its heating making up for what it
/// carries. Inside the Hadley cell the free air holds no contrast to rise along.
/// </summary>
public class Upglide(double buoyancyFrequency, double heatingKelvinPerSecond, Func<double, double, double, (double X, double Z)> passingWind,
    ISurroundings around, Func<double, double, double> tropics)
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;

    public double MetresPerSecond(double x, double z, double hours)
    {
        var here = around.At(x, z, hours);
        var (windX, windZ) = passingWind(x, z, hours);
        var carried = (1 - tropics(z, hours)) * (windX * here.GradientX + windZ * here.GradientZ);
        return Gravity * (heatingKelvinPerSecond - carried) / ((Kelvin + here.Celsius) * buoyancyFrequency * buoyancyFrequency);
    }
}
