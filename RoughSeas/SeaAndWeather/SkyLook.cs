using System;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

/// <summary>How vanilla draws one of its cloud tiles, each value 0 to 1.</summary>
/// <param name="Thickness">How much of a tile its cloud fills, and so how tall it towers unless it lies flat.</param>
/// <param name="Brightness">How bright its underside shows.</param>
/// <param name="Flat">1 for a sheet, 0 for a heap that towers by its thickness.</param>
public readonly record struct TileLook(double Thickness, double Opacity, double Brightness, double Flat)
{
    public static readonly TileLook Clear = new(0, 0, 1, 1);
}

/// <summary>
/// The sky a player sees, worked out from the sea map, the clock and the world's seed, so that players side by side see
/// one sky: each cloud tile vanilla draws, the light under the cloud, and the fog. Cumulus and the patches of a broken
/// layer are laid out at random by their cover, a generation at a time, and drift with the wind while they live; the
/// storms' towers and sheets stand where their cells and light rain are.
/// </summary>
public class SkyLook(SkyConfig config, SeaMap map, long seed, double tropopauseMetres)
{
    /// <summary>Vanilla's cloud tile, 50 blocks a side (CloudRendererBase.CloudTileSize).</summary>
    public const int TileBlocks = 50;
    private const double SecondsPerHour = 3600;
    private const double MetresPerKm = 1000;
    private const double GramsPerKg = 1000;
    private const double TallestHeightShare = 0.9;
    private const double LeastHeightShare = 0.1;

    private CloudOptics Optics => config.Optics;

    /// <summary>How the tile whose middle stands here is drawn: one tile shows one cloud, so a storm's tower stands in every tile its cell reaches into.</summary>
    public TileLook TileAt(double x, double z)
    {
        var sample = map.SkySample(x, z);
        var storms = map.StormCloudAt(x, z, TileBlocks / 2.0);
        if (storms.TowerMetres > 0) return Heap(storms.TowerMetres, Optics.OpticalDepth(storms.TowerKgPerSquareMetre, false));
        if (storms.SheetKgPerSquareMetre > 0) return Sheet(Optics.OpticalDepth(storms.SheetKgPerSquareMetre, false));
        var clouds = sample.Clouds;
        if (Drawn(x, z, sample, clouds.CumulusCover, config.CumulusGenerationHours, 1, Field.Cumulus)) return Heap(clouds.CumulusMetres, clouds.CumulusOpticalDepth);
        if (Drawn(x, z, sample, clouds.LayerCover, config.LayerGenerationHours, config.LayerPatchTiles, Field.Layer)) return Sheet(clouds.LayerOpticalDepth);
        return TileLook.Clear;
    }

    /// <summary>The share of the sun's and the sky's light that reaches the ground through the cloud over a place.</summary>
    public double LightThrough(double x, double z)
    {
        var storms = map.StormCloudAt(x, z);
        var through = map.SkySample(x, z).Clouds.Transmits(Optics);
        if (storms.TowerMetres > 0) through *= Optics.Transmits(Optics.OpticalDepth(storms.TowerKgPerSquareMetre, false));
        else if (storms.SheetKgPerSquareMetre > 0) through *= Optics.Transmits(Optics.OpticalDepth(storms.SheetKgPerSquareMetre, false));
        return through;
    }

    /// <summary>How bright a share of the full light shows.</summary>
    public double Shown(double share) => Optics.Shown(share);

    /// <summary>
    /// How much a metre of the air at a place dims what lies behind it: the fog of the lower air, the water it holds beyond
    /// saturation cooled at the ground, to the water at sea and to its own temperature there on land, and the rain.
    /// </summary>
    /// <param name="groundCelsius">What the air at the ground cools to: the water at sea, the air's own temperature there on land.</param>
    public double ExtinctionPerMetre(double x, double z, double groundCelsius, double pascals)
    {
        var sample = map.Sample(x, z);
        var holds = Moisture.Saturation(groundCelsius, pascals);
        var condensed = Math.Max(0, sample.Humidity - holds) / (1 + Moisture.LatentHeat / Moisture.SpecificHeat * Moisture.SaturationPerKelvin(groundCelsius, pascals));
        var kgPerCubicMetre = pascals / (Moisture.DryGasConstant * (Moisture.Kelvin + groundCelsius)) * condensed;
        var fog = condensed > 0 ? config.FogExtinctionPerKm * Math.Pow(kgPerCubicMetre * GramsPerKg, config.FogExtinctionPower) : 0;
        var rain = sample.RainMmPerHour > 0 ? config.RainExtinctionPerKm * Math.Pow(sample.RainMmPerHour, config.RainExtinctionPower) : 0;
        return (fog + rain) / MetresPerKm;
    }

    public bool IsSea(double x, double z) => map.Sample(x, z).Depth > 0;

    /// <summary>Whether the sky over a place is known, by the snapshots or by the far sky beyond them.</summary>
    public bool Covers(double x, double z) => map.CoversSky(x, z);

    public double WaterCelsius(double x, double z) => map.Sample(x, z).WaterCelsius;

    /// <summary>A heap towers as vanilla draws it, (thickness − 0.1)² of its tallest; one as deep as the troposphere stands as vanilla's tallest tower.</summary>
    [ReliesOnText("shaders/clouds.vsh", "pow(selfThickness - 0.1, 2) * heightmul")]
    private TileLook Heap(double metres, double opticalDepth) => new(
        LeastHeightShare + TallestHeightShare * Math.Sqrt(Math.Clamp(metres / tropopauseMetres, 0, 1)), CloudOptics.Opacity(opticalDepth),
        Optics.Shown(Optics.Transmits(opticalDepth)), 0);

    private TileLook Sheet(double opticalDepth) => new(1, CloudOptics.Opacity(opticalDepth), Optics.Shown(Optics.Transmits(opticalDepth)), 1);

    /// <summary>
    /// Whether a cloud of a field of this cover stands over a tile: clouds are born a generation at a time, each in a patch
    /// of its own drawn at random, live two generations and drift with the wind, so as many patches hold one as the cover says.
    /// </summary>
    private bool Drawn(double x, double z, SeaSample sample, double cover, double generationHours, double patchTiles, Field kind)
    {
        if (cover <= 0) return false;
        var share = 1 - Math.Sqrt(Math.Max(0, 1 - cover));
        var hours = map.Hours;
        var generation = (long)Math.Floor(hours / generationHours);
        var blocksAnHour = SecondsPerHour / map.BlockMetres;
        var patch = patchTiles * TileBlocks;
        for (var born = generation - 1; born <= generation; born++)
        {
            var age = hours - born * generationHours;
            var fromX = x - sample.WindX * blocksAnHour * age;
            var fromZ = z - sample.WindZ * blocksAnHour * age;
            if (Chance((long)Math.Floor(fromX / patch), (long)Math.Floor(fromZ / patch), born, kind) < share) return true;
        }
        return false;
    }

    /// <summary>A number from 0 to 1 that the seed, a patch, a generation and a field of cloud give, the same for everyone.</summary>
    private double Chance(long patchX, long patchZ, long generation, Field field)
    {
        var random = chances ??= new LCGRandom();
        random.SetWorldSeed(seed + FieldSeeds * (1 + (int)field));
        random.InitPositionSeed((int)patchX, (int)generation, (int)patchZ);
        return random.NextDouble();
    }

    /// <summary>One for each thread that asks: vanilla's cloud thread, and the main thread for the light at the player.</summary>
    [ThreadStatic] private static LCGRandom? chances;

    /// <summary>Not from data: keeps each field's draws apart from the other's and from the storms'.</summary>
    private const long FieldSeeds = 2654435761;

    /// <summary>The fields of cloud laid out at random by their cover, each drawn apart from the other.</summary>
    private enum Field
    {
        Cumulus,
        Layer
    }
}
