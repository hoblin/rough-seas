using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// Air carried toward colder air at its own height rises along the sloping isentropes, air carried toward warmer air sinks, and the troposphere's
/// radiative cooling sinks it all: w = g (Q − V·∇θ) / (θ N²), from the thermodynamic equation (Holton and Hakim, An Introduction to Dynamic Meteorology).
/// </summary>
public class Upglide(Globe globe, double buoyancyFrequency, double heatingKelvinPerSecond, Func<double, double, double, (double X, double Z)> freeWind,
    Func<double, double, double, double> celsius, int stepBlocks)
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;

    public double MetresPerSecond(double x, double z, double hours)
    {
        var across = globe.Metres(2 * stepBlocks);
        var gradientX = (celsius(x + stepBlocks, z, hours) - celsius(x - stepBlocks, z, hours)) / across;
        var gradientZ = (celsius(x, z + stepBlocks, hours) - celsius(x, z - stepBlocks, hours)) / across;
        var (windX, windZ) = freeWind(x, z, hours);
        var kelvin = Kelvin + celsius(x, z, hours);
        return Gravity * (heatingKelvinPerSecond - windX * gradientX - windZ * gradientZ) / (kelvin * buoyancyFrequency * buoyancyFrequency);
    }
}
