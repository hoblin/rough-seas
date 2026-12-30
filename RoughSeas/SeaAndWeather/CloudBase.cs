using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What crosses the cloud base over a stretch, all of it in kg/m² but the shares, heights and humidities.</summary>
/// <param name="FootMetres">The cloud base the lower air has come to.</param>
/// <param name="LowerKg">The lower air up to it.</param>
/// <param name="BandKg">The band of upper air the lower air has grown into, and <paramref name="BandVapour"/> its vapour; nothing where it has sunk and its top goes over to the upper air.</param>
/// <param name="EntrainedVapour">The vapour entrainment carries up, out of the lower air into the upper air's foot, up to <paramref name="EntrainedToMetres"/>; down where negative.</param>
/// <param name="LiftedShare">The share of the lower air a slope or a glide lifts bodily over its base, its vapour going up with it.</param>
/// <param name="InflowHumidity">The lower air's vapour as it rises into the upper air.</param>
public readonly record struct Crossing(double FootMetres, double LowerKg, double BandKg, double BandVapour, double EntrainedVapour, double EntrainedToMetres,
    double LiftedShare, double InflowHumidity);

/// <summary>
/// The one place the two layers of the air meet. Each states itself; this says what crosses the lower air's cloud base and
/// which way, and each applies its own side. Air crosses as the base moves; as entrainment draws the free air just over
/// the base down into the lower air, an equal mass going up, which carries the difference of their vapour (the mixed
/// layer's budget, Lilly 1968, where the free air sinking onto the base brings nothing across of itself); and as a slope
/// or a glide lifts the lower air bodily. Where winds meet, the lower air that rises is replaced from the sides by more of
/// the same, and loses nothing.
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

        var density = levels.Density(foot, upper.AboveCelsius, upper.AloftKelvin);
        var entrainedTo = Math.Min(levels.TopMetres, foot + config.EntrainmentMps * step.Seconds);
        var (aboveKg, aboveVapour) = foot < was ? (0.0, 0.0) : upper.Band(foot, entrainedTo);
        var entrained = 0.0;
        if (lowerKg > 0 && aboveKg > 0)
        {
            var share = 1 - Math.Exp(-aboveKg * (1 / lowerKg + 1 / aboveKg));
            entrained = (lowerHumidity - aboveVapour / aboveKg) * share * lowerKg * aboveKg / (lowerKg + aboveKg);
        }
        var afterLower = lowerKg > 0 ? lowerHumidity - entrained / lowerKg : lowerHumidity;

        var liftedKg = density * Math.Max(0, levels.LiftedMps(step, foot, config.BoundaryLayerMetres, upper.AboveCelsius, upper.AloftKelvin)) * step.Seconds;
        var lifted = lowerKg > 0 ? 1 - Math.Exp(-liftedKg / lowerKg) : 0;
        return new Crossing(foot, lowerKg, bandKg, bandVapour, entrained, entrainedTo, lifted, afterLower);
    }
}
