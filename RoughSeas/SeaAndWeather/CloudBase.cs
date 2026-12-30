using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What crosses the cloud base over a stretch, all of it in kg/m² but the pressures and the share.</summary>
/// <param name="FootPascals">The cloud base the lower air has come to.</param>
/// <param name="LowerKg">The lower air up to it.</param>
/// <param name="BandKg">The band of upper air the lower air has grown into, with its potential temperature by weight, <paramref name="BandThetaKg"/>, and its vapour; nothing where it has sunk and its top goes over to the upper air.</param>
/// <param name="EntrainedThetaKg">The potential temperature by weight entrainment carries up, out of the lower air into the upper air's foot up to <paramref name="EntrainedToPascals"/>, and <paramref name="EntrainedVapour"/> the vapour; down where negative.</param>
/// <param name="BandCloud">The cloud water of that band, which evaporates in the lower air, and <paramref name="EntrainedCloud"/> what entrainment brings down of the cloud over the base.</param>
public readonly record struct Crossing(double FootPascals, double LowerKg, double BandKg, double BandThetaKg, double BandVapour, double BandCloud, double EntrainedThetaKg,
    double EntrainedVapour, double EntrainedCloud, double EntrainedToPascals);

/// <summary>
/// The boundary between the delivering and the storing air (see <see cref="Air"/>), and the one place they meet. It
/// holds no state and changes neither: each states itself; this says what air crosses the lower air's cloud base and
/// which way, each portion with its heat and its water, and each layer applies its own side: what one gives, the
/// other takes. Air crosses as the base moves; as entrainment draws the free air just over the base down into the lower
/// air, an equal mass going up (the mixed layer's budget, Lilly 1968, where the free air sinking onto the base brings
/// nothing across of itself). Where winds meet or a glide draws it, the lower air that rises into the upper air is
/// replaced from the sides by more of the same, and loses nothing; a slope lifts it whole, cooling it, so its base comes
/// down and its top goes over to the upper air as the base moves. Where neither the
/// sea's or the ground's warmth nor the wind stirs it, it is cooled from below and lies stable, and stops delivering: its
/// base holds where it stood and nothing is entrained, so cooled to saturation it is fog as deep as it was, while rising
/// air still lifts it into cloud. A fog stirred again, over warmer water or in a fresher wind, delivers again and lifts.
/// </summary>
public class CloudBase(AirConfig config)
{
    public Crossing Between(LowerAir lower, UpperAir upper, in AirStep step, bool stirred)
    {
        var surface = upper.SurfacePascals;
        var was = upper.FootPascals;
        var cloudBase = lower.Metres(surface, upper.TopMetres);
        var delivers = stirred;
        var foot = delivers ? upper.PascalsAt(cloudBase) : was;
        var lowerKg = (surface - foot) / Moisture.Gravity;
        var (theta, humidity) = (lower.Theta(surface), lower.Humidity);
        var (bandKg, bandThetaKg, bandVapour, bandCloud) = foot < was ? upper.Band(was, foot) : (0.0, 0.0, 0.0, 0.0);
        if (lowerKg > 0 && bandKg > 0)
            (theta, humidity) = ((theta * (lowerKg - bandKg) + bandThetaKg) / lowerKg, (humidity * (lowerKg - bandKg) + bandVapour) / lowerKg);

        var top = upper.TopPascals(upper.Levels.Count - 1);
        var entrainedTo = Math.Max(top, foot - Moisture.Gravity * upper.DensityAt(upper.MetresAt(foot)) * config.EntrainmentMps * step.Seconds);
        var (aboveKg, aboveThetaKg, aboveVapour, aboveCloud) = foot > was ? (0.0, 0.0, 0.0, 0.0) : upper.Band(foot, entrainedTo);
        var (entrainedTheta, entrainedVapour, entrainedCloud) = (0.0, 0.0, 0.0);
        if (lowerKg > 0 && aboveKg > 0 && delivers)
        {
            var traded = lowerKg * aboveKg / (lowerKg + aboveKg);
            (entrainedTheta, entrainedVapour, entrainedCloud) = ((theta - aboveThetaKg / aboveKg) * traded, (humidity - aboveVapour / aboveKg) * traded, aboveCloud / aboveKg * traded);
        }

        return new Crossing(foot, lowerKg, bandKg, bandThetaKg, bandVapour, bandCloud, entrainedTheta, entrainedVapour, entrainedCloud, entrainedTo);
    }
}
