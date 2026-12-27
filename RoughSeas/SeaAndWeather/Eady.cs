using System;

namespace RoughSeas.SeaAndWeather;

public static class Eady
{
    private const double Gravity = 9.81;

    public static double GrowthPerSecond(double gradient, double kelvin, double coriolis, double wavelengthMetres, double buoyancyFrequency, double depthMetres)
    {
        if (coriolis <= 0 || gradient <= 0) return 0;
        var half = Math.PI / wavelengthMetres * buoyancyFrequency * depthMetres / coriolis;
        var unstable = (1 / Math.Tanh(half) - half) * (half - Math.Tanh(half));
        return unstable > 0 ? Gravity * gradient / (buoyancyFrequency * kelvin) * Math.Sqrt(unstable) : 0;
    }
}
