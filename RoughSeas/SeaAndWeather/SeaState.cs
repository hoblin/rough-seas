using System;

namespace RoughSeas.SeaAndWeather;

/// <param name="WindX">Wind towards east, m/s.</param>
/// <param name="WindZ">Wind towards south, m/s.</param>
/// <param name="Beaufort">Force on the Beaufort scale.</param>
/// <param name="WaveHeight">Significant wave height of the wind sea, m: from the wind, the fetch and the depth of the water here.</param>
/// <param name="WavePeriod">Peak period of the wind sea, s.</param>
/// <param name="StormPresence">0 to 1, the named low's own wind here against a gale's.</param>
/// <param name="StormCode">The name of the storm here, from the strongest wind the low reaching it blows, or null.</param>
public readonly record struct SeaState(
    double WindX,
    double WindZ,
    int Beaufort,
    double WaveHeight,
    double WavePeriod,
    double StormPresence,
    string? StormCode)
{
    public double WindSpeed => Math.Sqrt(WindX * WindX + WindZ * WindZ);

    /// <summary>The compass direction the wind blows from, 0 north, 90 east.</summary>
    public double WindFromDegrees => Compass.FromDegrees(WindX, WindZ);
}

/// <param name="Clouds">The cloud the large weather's air holds, without the showers' and thunderstorms' own.</param>
/// <param name="Humidity">The specific humidity of the lowest kilometre of air, kg/kg.</param>
/// <param name="Strikes">Ground strikes from showers and thunderstorms, a square kilometre an hour.</param>
/// <param name="ChillKelvin">How much colder a storm's outflow has made the air here, already taken from <see cref="AirWarmth"/>.</param>
public readonly record struct SeaSample(
    double WindX,
    double WindZ,
    double StormPresence,
    double RainMmPerHour,
    double WaveHeight,
    double WavePeriod,
    double CurrentX,
    double CurrentZ,
    double WaterCelsius,
    double Depth = 0,
    double AirWarmth = 0,
    double StormRank = 0,
    double EverydayWaveHeight = 0,
    double EverydayWavePeriod = 0,
    CloudCover Clouds = default,
    double Humidity = 0,
    double Strikes = 0,
    double ChillKelvin = 0)
{
    public double WindSpeed => Math.Sqrt(WindX * WindX + WindZ * WindZ);

    /// <summary>The large weather it holds with what the storms there add to it.</summary>
    public SeaSample With(ConvectionHere storms) => this with
    {
        WindX = WindX + storms.GustX,
        WindZ = WindZ + storms.GustZ,
        RainMmPerHour = RainMmPerHour + storms.RainMmPerHour,
        AirWarmth = AirWarmth - storms.CoolingKelvin,
        Strikes = storms.Strikes,
        ChillKelvin = storms.CoolingKelvin
    };
}
