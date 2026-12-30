using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What crosses the cloud base over a stretch, all of it in kg/m² but the shares and humidities.</summary>
/// <param name="FootMetres">The cloud base the lower air has come to.</param>
/// <param name="LowerKg">The lower air up to it.</param>
/// <param name="BandKg">The band of upper air the lower air has grown into, and <paramref name="BandVapour"/> its vapour; nothing where it has sunk and its top goes over to the upper air.</param>
/// <param name="EntrainedVapour">The vapour entrainment carries up, out of the lower air into the upper's foot; down where negative.</param>
/// <param name="SinkingShare">The share of the lower air the sinking upper air replaces, at <paramref name="SinkingHumidity"/>.</param>
/// <param name="InflowHumidity">The lower air's vapour as it rises into the upper air.</param>
public readonly record struct Crossing(double FootMetres, double LowerKg, double BandKg, double BandVapour, double EntrainedVapour, double SinkingShare,
    double SinkingHumidity, double InflowHumidity);

/// <summary>
/// The one place the two layers of the air meet. Each states itself; this says what crosses the lower air's cloud base and
/// which way, and each applies its own side. Air crosses as the base moves, as the free air sinks onto it, and as
/// entrainment trades equal masses across it, which carries the difference of their vapour.
/// </summary>
public class CloudBase(AirConfig config)
{
    public Crossing Between(LowerAir lower, UpperAir upper, in AirStep step)
    {
        var levels = upper.Levels;
        var (was, foot) = (upper.FootMetres, lower.Metres(config.SurfacePascals, levels.TopMetres));
        var lowerKg = levels.Mass(0, foot, upper.AboveCelsius);
        var (bandKg, bandVapour) = foot > was ? upper.Band(was, foot) : (0.0, 0.0);
        var lowerHumidity = lowerKg > 0 && bandKg > 0 ? (lower.Humidity * (lowerKg - bandKg) + bandVapour) / lowerKg : lower.Humidity;
        var footHumidity = foot < was ? lowerHumidity : upper.HumidityAt(levels.Containing(foot));

        var footKg = levels.Mass(foot, levels.Top(levels.Containing(foot)), upper.AboveCelsius);
        var entrained = 0.0;
        if (lowerKg > 0 && footKg > 0)
        {
            var mixedKg = levels.Density(foot, upper.AboveCelsius, upper.AloftKelvin) * config.EntrainmentMps * step.Seconds;
            var share = 1 - Math.Exp(-mixedKg * (1 / lowerKg + 1 / footKg));
            entrained = (lowerHumidity - footHumidity) * share * lowerKg * footKg / (lowerKg + footKg);
        }
        var afterLower = lowerKg > 0 ? lowerHumidity - entrained / lowerKg : lowerHumidity;
        var afterFoot = footKg > 0 ? footHumidity + entrained / footKg : footHumidity;

        var sinkingMps = -Math.Min(0, step.MpsAt(foot, config.BoundaryLayerMetres));
        var sinking = foot > 0 ? 1 - Math.Exp(-sinkingMps * step.Seconds / foot) : sinkingMps > 0 ? 1 : 0;
        return new Crossing(foot, lowerKg, bandKg, bandVapour, entrained, sinking, afterFoot, afterLower);
    }
}
