using System.Globalization;
using Newtonsoft.Json;
using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;
using RoughSeas.Tests.Climate;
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

    public static SeaWeatherConfig Config() => config.Value;

    public static SeaWeatherModel Model(long seed, double latitude = NorthernLatitude) => Model(seed, _ => latitude);

    public static SeaWeatherModel Model(long seed, Func<double, double> latitude)
    {
        var climate = ClimateFixtures.Climate(seed);
        return new(seed, Config(), climate, Basins(seed), latitude, HoursPerYear, BlockMetres, (x, z, _) => climate.At(x, z).Celsius,
            ClimateFixtures.Config().Seasons.SeawaterFreezingCelsius);
    }

    public static OceanBasins Basins(long seed, string landcover = "0.3") =>
        new(ClimateFixtures.Ocean(seed, landcover), new OceanCalibration(ClimateFixtures.Config().Ocean), Config().Currents);

    public const double TropicalZ = 928000;

    public static Storm[] YearOfStorms(SeaWeatherModel model, double z = 512000) =>
        Enumerable.Range(0, 24)
            .SelectMany(fortnight => model.Storms.Active(512000, z, fortnight * HoursPerYear / 24, range: 30000))
            .Distinct()
            .ToArray();
}
