using System.Globalization;
using Newtonsoft.Json;
using RoughSeas.Climate;
using Vintagestory.API.MathTools;
using Vintagestory.ServerMods;

namespace RoughSeas.Tests.Climate;

public static class ClimateFixtures
{
    public const int MapSize = 1024000;
    public const int RegionSize = 512;

    private static readonly Lazy<ClimateConfig> config = new(() =>
        JsonConvert.DeserializeObject<ClimateConfig>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "climate.json")))!);

    public static ClimateConfig Config() => config.Value;

    public static MapLayerBase ClimateLayer(long seed) =>
        GenMaps.GetClimateMapGen(seed + 1, new NoiseClimateRealistic(seed, (double)MapSize / TerraGenConfig.climateMapScale / TerraGenConfig.climateMapSubScale, 50000, 6, 14));

    public static WorldClimate Climate(long seed) =>
        new(new RegionMaps((_, _) => null, () => ClimateLayer(seed), RegionSize / TerraGenConfig.climateMapScale, WorldClimate.Padding), RegionSize);

    public static WorldOceanMap Ocean(long seed, string landcover = "0.3") =>
        new(new RegionMaps((_, _) => null, () => GenMaps.GetOceanMapGen(seed + 1873, float.Parse(landcover, CultureInfo.InvariantCulture), TerraGenConfig.oceanMapScale, 1,
            [new XZ(MapSize / 2 / TerraGenConfig.oceanMapScale, MapSize / 2 / TerraGenConfig.oceanMapScale)], false), RegionSize / WorldOceanMap.PixelSize, WorldOceanMap.Padding));
}
