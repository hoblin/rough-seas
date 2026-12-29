using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The sea and weather state, on either side: the server computes it, and a client reads the map the server sends it.
/// Reach it with <c>api.ModLoader.GetModSystem&lt;SeaWeatherSystem&gt;()</c>.
/// </summary>
public interface ISeaWeather
{
    /// <summary>The time the sea keeps, and every mechanic of ours at sea with it.</summary>
    SeaClock Clock { get; }

    /// <summary>The state at a block position now. Positions are absolute block coordinates.</summary>
    SeaState At(double x, double z);

    /// <summary>The ocean current and the water's temperature at a block position.</summary>
    SeaCurrent CurrentAt(double x, double z);
}

/// <summary>The model itself, on the server alone: <c>SeaWeatherSystem.Model</c>.</summary>
public interface ISeaModel : ISeaWeather
{
    /// <summary>The state at a block position at a game time, in total game hours.</summary>
    SeaState At(double x, double z, double totalHours);

    /// <summary>Gales and hurricanes, not showers or thunderstorms, whose reach overlaps a circle of <paramref name="range"/> blocks around a position, now.</summary>
    IEnumerable<Low> StormsWithin(double x, double z, double range);

    /// <summary>Whether the world's ocean map puts open sea at a position, built or not; coarse, a few dozen blocks to a cell.</summary>
    bool IsSea(double x, double z);

    /// <summary>The lows and highs alone at a position and game time: their wind and pressure, their presence, and the storm among them with its name.</summary>
    WindSample StormsAt(double x, double z, double totalHours);
}

/// <summary>What vanilla's channels and our renderers read, on either side: the sea map, built by the server and received by a client.</summary>
public interface ISeaSource
{
    SeaSample Sample(double x, double z);

    (double X, double Z) Wind(double x, double z);

    /// <summary>The wind of the large weather alone, without the gusts of showers and thunderstorms.</summary>
    (double X, double Z) LargeWind(double x, double z);

    double StormPresence(double x, double z);

    SeaState At(double x, double z);

    SeaCurrent CurrentAt(double x, double z);

    float? RainCloudness(double x, double z, double totalDays);

    double RegionMps(int regionX, int regionZ);

    WaveGeneration Generation(double x, double z, long slot);
}
