using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

/// <summary>What an air holds over a square metre, read through what its layers state, for checking that a process neither makes nor loses it.</summary>
internal static class AirBudget
{
    /// <summary>The heat dry air takes for a kelvin at constant pressure, J/(kg K) (AMS Glossary, specific heat capacity).</summary>
    public const double SpecificHeat = 1004;

    /// <summary>The heat water takes to evaporate at 0 °C, J/kg (AMS Glossary, latent heat).</summary>
    public const double LatentHeat = 2.501e6;

    private const double Gravity = 9.81;

    public static double LowerKg(Air air) => (air.Upper.SurfacePascals - air.Upper.FootPascals) / Gravity;

    /// <summary>All its water, kg/m²: the lower air's vapour and fog and the upper air's vapour and cloud water.</summary>
    public static double AllWater(Air air)
    {
        var upper = air.Upper.Band(air.Upper.FootPascals, toPascals: 0);
        return (air.Lower.Humidity + air.Lower.Fog) * LowerKg(air) + upper.Vapour + upper.Cloud;
    }

    /// <summary>Its potential temperature by weight, K kg/m², which air keeps as it rises and sinks with no heat exchanged.</summary>
    public static double ThetaKg(Air air) => air.Lower.Theta(air.Upper.SurfacePascals) * LowerKg(air) + air.Upper.Band(air.Upper.FootPascals, toPascals: 0).ThetaKg;

    /// <summary>The heat of the upper air's own air, J/m²: c_p T over each level's mass.</summary>
    public static double Heat(UpperAir upper)
    {
        var joules = 0.0;
        for (var level = 0; level < upper.Levels.Count; level++)
            joules += SpecificHeat * upper.OwnMass(level) * upper.KelvinAt(level, upper.OwnMiddlePascals(level));
        return joules;
    }

    /// <summary>The upper air's water at one level, vapour and cloud water, kg/kg.</summary>
    public static double WaterAt(UpperAir upper, int level) => upper.HumidityAt(level) + upper.CloudAt(level);

    /// <summary>A copy of an upper air with cloud water put into some of its levels.</summary>
    public static UpperAir WithCloud(UpperAir upper, params (int Level, double KgPerKg)[] clouds)
    {
        var cloud = upper.Clouds.ToArray();
        foreach (var (level, kgPerKg) in clouds) cloud[level] += kgPerKg;
        return new UpperAir(upper.Levels, upper.SurfacePascals, upper.FootPascals, upper.Thetas.ToArray(), upper.Vapours.ToArray(), cloud);
    }

    /// <summary>A copy of an upper air with its vapour scaled at one level.</summary>
    public static UpperAir WithVapour(UpperAir upper, int level, double times)
    {
        var vapour = upper.Vapours.ToArray();
        vapour[level] *= times;
        return new UpperAir(upper.Levels, upper.SurfacePascals, upper.FootPascals, upper.Thetas.ToArray(), vapour, upper.Clouds.ToArray());
    }
}
