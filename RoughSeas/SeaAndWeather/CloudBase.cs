using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What crosses the cloud base over a stretch, all of it in kg/m² but the pressures and the share.</summary>
/// <param name="FootPascals">The cloud base the lower air has come to.</param>
/// <param name="LowerKg">The lower air up to it.</param>
/// <param name="BandKg">The band of upper air the lower air has grown into, with its potential temperature by weight, <paramref name="BandThetaKg"/>, and its vapour; nothing where it has sunk and its top goes over to the upper air.</param>
/// <param name="EntrainedThetaKg">The potential temperature by weight entrainment carries up, out of the lower air into the upper air's foot up to <paramref name="EntrainedToPascals"/>, and <paramref name="EntrainedVapour"/> the vapour; down where negative.</param>
/// <param name="LiftedShare">The share of the lower air a slope or a glide lifts bodily over its base, its vapour going up with it.</param>
/// <param name="BandCloud">The cloud water of that band, which evaporates in the lower air, and <paramref name="EntrainedCloud"/> what entrainment brings down of the cloud over the base.</param>
public readonly record struct Crossing(double FootPascals, double LowerKg, double BandKg, double BandThetaKg, double BandVapour, double BandCloud, double EntrainedThetaKg,
    double EntrainedVapour, double EntrainedCloud, double EntrainedToPascals, double LiftedShare);

/// <summary>
/// The one place the two layers of the air meet. Each states itself; this says what air crosses the lower air's cloud
/// base and which way, each portion with its heat and its water, and each layer applies its own side: what one gives, the
/// other takes. Air crosses as the base moves; as entrainment draws the free air just over the base down into the lower
/// air, an equal mass going up (the mixed layer's budget, Lilly 1968, where the free air sinking onto the base brings
/// nothing across of itself); and as a slope or a glide lifts the lower air bodily. Where winds meet, the lower air that
/// rises is replaced from the sides by more of the same, and loses nothing. A lower air in fog is stable and stops
/// delivering: its base holds where it stood and nothing is entrained, while rising air still lifts it into cloud.
/// </summary>
public class CloudBase(AirConfig config)
{
    public Crossing Between(LowerAir lower, UpperAir upper, in AirStep step)
    {
        var surface = upper.SurfacePascals;
        var was = upper.FootPascals;
        var cloudBase = lower.Metres(surface, upper.TopMetres);
        var foggy = lower.Foggy || cloudBase <= 0;
        var foot = foggy ? was : upper.PascalsAt(cloudBase);
        var lowerKg = (surface - foot) / Moisture.Gravity;
        var (theta, humidity) = (lower.Theta(surface), lower.Humidity);
        var (bandKg, bandThetaKg, bandVapour, bandCloud) = foot < was ? upper.Band(was, foot) : (0.0, 0.0, 0.0, 0.0);
        if (lowerKg > 0 && bandKg > 0)
            (theta, humidity) = ((theta * (lowerKg - bandKg) + bandThetaKg) / lowerKg, (humidity * (lowerKg - bandKg) + bandVapour) / lowerKg);

        var top = upper.TopPascals(upper.Levels.Count - 1);
        var entrainedTo = Math.Max(top, foot - Moisture.Gravity * upper.DensityAt(upper.MetresAt(foot)) * config.EntrainmentMps * step.Seconds);
        var (aboveKg, aboveThetaKg, aboveVapour, aboveCloud) = foot > was ? (0.0, 0.0, 0.0, 0.0) : upper.Band(foot, entrainedTo);
        var (entrainedTheta, entrainedVapour, entrainedCloud) = (0.0, 0.0, 0.0);
        if (lowerKg > 0 && aboveKg > 0 && !foggy)
        {
            var share = 1 - Math.Exp(-aboveKg * (1 / lowerKg + 1 / aboveKg));
            var traded = share * lowerKg * aboveKg / (lowerKg + aboveKg);
            (entrainedTheta, entrainedVapour, entrainedCloud) = ((theta - aboveThetaKg / aboveKg) * traded, (humidity - aboveVapour / aboveKg) * traded, aboveCloud / aboveKg * traded);
        }

        var footMetres = upper.MetresAt(foot);
        var liftedKg = upper.DensityAt(footMetres) * Math.Max(0, upper.LiftedMps(step, footMetres, config.BoundaryLayerMetres)) * step.Seconds;
        var lifted = lowerKg > 0 ? 1 - Math.Exp(-liftedKg / lowerKg) : 0;
        return new Crossing(foot, lowerKg, bandKg, bandThetaKg, bandVapour, bandCloud, entrainedTheta, entrainedVapour, entrainedCloud, entrainedTo, lifted);
    }
}
