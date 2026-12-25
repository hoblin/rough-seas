using System;
using RoughSeas.Climate;
using System.Linq;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

/// <summary>The weather's ordinary rain: showers that fall as large a share of the hours as the climate's rainfall gives.</summary>
public class Showers
{
    private const int DistributionSamples = 50000;

    private readonly ShowersConfig config;
    private readonly WorldClimate climate;
    private readonly NormalizedSimplexNoise noise;
    private readonly double[] distribution;

    public Showers(long seed, ShowersConfig config, WorldClimate climate)
    {
        this.config = config;
        this.climate = climate;
        noise = NormalizedSimplexNoise.FromDefaultOctaves(3, 1, 0.5, seed + 60457);
        var spread = new Random(1);
        distribution = Enumerable.Range(0, DistributionSamples)
            .Select(_ => noise.Noise(spread.NextDouble() * 1e5, spread.NextDouble() * 1e5, spread.NextDouble() * 1e5))
            .Order()
            .ToArray();
    }

    [ReliesOnText("worldgen/blockpatches/other.json", "maxRain: 0.25")]
    [ReliesOnText("worldgen/treengenproperties.json", "MinRain: 185")]
    public double CloudnessAt(double x, double z, double hours)
    {
        var rainfall = climate.At(x, z).Rainfall;
        var raining = Exceeded(config.ShareAt(rainfall));
        var cloud = noise.Noise(x / config.SpatialScale, z / config.SpatialScale, hours / config.TimeScaleHours);
        return GameMath.Clamp((cloud - raining) / config.Span + 0.5, 0, 0.5 + config.WettestRain * rainfall);
    }

    private double Exceeded(double share) => distribution[(int)Math.Round((1 - Math.Clamp(share, 0, 1)) * (distribution.Length - 1))];
}
