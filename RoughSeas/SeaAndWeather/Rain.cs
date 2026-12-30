using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The rain out of one air, kg/m²: what of its upper air's cloud water grows to rain, and what storms draw out of it.
/// </summary>
public class Rain(AirConfig config)
{
    private const double SecondsPerHour = 3600;

    public double Fallen { get; private set; }

    public void Receive(double kilograms) => Fallen += kilograms;

    /// <summary>
    /// Rain out of the upper air's cloud passes through the air under it, the lower air's and the upper air's below its
    /// lowest cloud, as a whole. That air evaporates of it as fast as it falls short of saturation, at
    /// β = a s [√(p / p_s) / b · P]^c a second (Kessler 1969 as Tiedtke 1993, eq. 35, has it, the share s for rain), so it
    /// takes a share 1 − e^(−β Δt) of its shortfall, no more than the rain; the rest reaches the ground. What evaporates goes
    /// to each by what it falls short, and the heat it took cools it. The shortfall closes as it moistens, so a rain
    /// reaches the ground only once its air has drunk.
    /// </summary>
    public void Fall(Air air, double kilograms, in AirStep step)
    {
        if (kilograms <= 0 || step.Seconds <= 0) return;
        var (lower, upper) = (air.Lower, air.Upper);
        var lowerKg = (upper.SurfacePascals - upper.FootPascals) / Moisture.Gravity;
        var lowerShort = lower.Shortfall(lowerKg, upper.SurfacePascals);
        var (upperShort, pressureShare) = upper.ShortfallUnderCloud();
        var shortfall = lowerShort + upperShort;
        var evaporated = Math.Min(kilograms, shortfall * (1 - Math.Exp(-EvaporatesPerSecond(kilograms / step.Seconds, pressureShare) * step.Seconds)));
        if (shortfall > 0)
        {
            lower.Evaporate(evaporated * lowerShort / shortfall, lowerKg);
            upper.EvaporateUnderCloud(evaporated * upperShort / shortfall);
        }
        Receive(kilograms - evaporated);
    }

    /// <summary>The large weather's rain at the ground here now: how fast the cloud water of its upper air grows to rain, less what evaporates on its way down into the air under it, at the same rate as the air's own life has it.</summary>
    public double MmPerHour(in AirState air, AirLevels levels, double seaShare)
    {
        var upper = air.Upper(levels);
        var raining = upper.RainingPerSecond(seaShare);
        if (raining <= 0) return 0;
        var (upperShort, pressureShare) = upper.ShortfallUnderCloud();
        var shortfall = air.Lower().Shortfall((upper.SurfacePascals - upper.FootPascals) / Moisture.Gravity, upper.SurfacePascals) + upperShort;
        return Math.Max(0, raining - shortfall * EvaporatesPerSecond(raining, pressureShare)) * SecondsPerHour;
    }

    /// <summary>β, the share of its shortfall the air under a rain of so much, kg m⁻² s⁻¹, takes up a second.</summary>
    private double EvaporatesPerSecond(double raining, double pressureShare)
    {
        var law = config.RainEvaporation;
        return law.PerSecond * law.RainShare * Math.Pow(Math.Sqrt(pressureShare) / law.FluxKgPerSquareMetreSecond * raining, law.Power);
    }
}
