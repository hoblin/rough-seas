using System.Globalization;
using Newtonsoft.Json;
using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.ServerMods;

namespace RoughSeas.Tests.SeaAndWeather;

public static class Fixtures
{
    public const double NorthernLatitude = 0.5;
    public const double TropicalLatitude = 15.0 / 90;
    public const double HoursPerYear = 12 * 9 * 24;
    public const double BlockMetres = 200;

    private static readonly Lazy<SeaWeatherConfig> config = new(() =>
        JsonConvert.DeserializeObject<SeaWeatherConfig>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "seaweather.json")))!);

    private static readonly Lazy<ClimateConfig> climateConfig = new(() =>
        JsonConvert.DeserializeObject<ClimateConfig>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "climate.json")))!);

    public static SeaWeatherConfig Config() => config.Value;

    public static ClimateConfig ClimateConfig() => climateConfig.Value;

    public const int MapSize = 1024000;

    public static SeaWeatherModel Model(long seed, double latitude = NorthernLatitude) => Model(seed, _ => latitude);

    public static SeaWeatherModel Model(long seed, Func<double, double> latitude) =>
        new(seed, Config(), Climate(seed), Basins(seed), latitude, HoursPerYear, BlockMetres);

    public const int RegionSize = 512;

    public static MapLayerBase ClimateLayer(long seed) =>
        GenMaps.GetClimateMapGen(seed + 1, new NoiseClimateRealistic(seed, (double)MapSize / TerraGenConfig.climateMapScale / TerraGenConfig.climateMapSubScale, 50000, 6, 14));

    public static WorldClimate Climate(long seed) =>
        new(new RegionMaps((_, _) => null, () => ClimateLayer(seed), RegionSize / TerraGenConfig.climateMapScale, WorldClimate.Padding), RegionSize);

    public static OceanBasins Basins(long seed, string landcover = "0.3") =>
        new(Ocean(seed, landcover), new OceanCalibration(ClimateConfig().Ocean), Config().Currents);

    public static WorldOceanMap Ocean(long seed, string landcover = "0.3") =>
        new(new RegionMaps((_, _) => null, () => GenMaps.GetOceanMapGen(seed + 1873, float.Parse(landcover, CultureInfo.InvariantCulture), TerraGenConfig.oceanMapScale, 1,
            [new XZ(MapSize / 2 / TerraGenConfig.oceanMapScale, MapSize / 2 / TerraGenConfig.oceanMapScale)], false), RegionSize / WorldOceanMap.PixelSize, WorldOceanMap.Padding));

    public const double TropicalZ = 928000;

    public static Storm[] YearOfStorms(SeaWeatherModel model, double z = 512000) =>
        Enumerable.Range(0, 24)
            .SelectMany(fortnight => model.Storms.Active(512000, z, fortnight * HoursPerYear / 24, range: 30000))
            .Distinct()
            .ToArray();
}
