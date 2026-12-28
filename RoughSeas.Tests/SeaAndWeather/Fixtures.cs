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
    public const double HoursPerDay = 24;
    public const double HoursPerYear = 12 * 9 * HoursPerDay;
    public const double BlockMetres = 200;

    private static readonly Lazy<SeaWeatherConfig> config = new(() =>
        JsonConvert.DeserializeObject<SeaWeatherConfig>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "seaweather.json")))!);

    public static SeaWeatherConfig Config() => config.Value;

    public static SeaWeatherModel Model(long seed) => Model(seed, ClimateFixtures.Latitude(seed));

    public static SeaWeatherModel Model(long seed, Func<double, double> latitude)
    {
        var climate = ClimateFixtures.Climate(seed);
        var map = ClimateMap(seed, latitude);
        var seasons = map.Seasons;
        double Seasonal(double x, double z, double hours) =>
            climate.At(x, z).Celsius + seasons.Air(latitude(z), map.YearRel(Math.Floor(hours / HoursPerDay)), null, map.Static.SeaShareAt(x, z));
        return new(seed, Config(), climate, map, Basins(seed), latitude, HoursPerDay, HoursPerYear, BlockMetres,
            (x, z, _) => climate.At(x, z).Celsius, ClimateFixtures.Config().Seasons.SeawaterFreezingCelsius, Seasonal, ClimateFixtures.MapSize,
            ClimateFixtures.MapSize / 2.0, ClimateFixtures.PolarEquator, (x, z, hours) => new DaysHeat(Daytime(climate.At(x, z).Rainfall, hours), Daytime(0, hours)));
    }

    /// <summary>Vanilla's daily swing (<c>ModTemperature.updateTemperature</c>): 18 − 13 × rainfall from end to end, coldest at 4:00 and warmest at 16:00.</summary>
    public static double Daytime(double rainfall, double hours)
    {
        var fromFour = Math.Abs(GameMath.CyclicValueDistance(4, hours % HoursPerDay, HoursPerDay) / 12);
        return (GameMath.SmoothStep(fromFour) - 0.5) * (18 - rainfall * 13);
    }

    public static ClimateMap ClimateMap(long seed, Func<double, double> latitude)
    {
        var climate = ClimateFixtures.Climate(seed);
        var ocean = ClimateFixtures.Ocean(seed);
        var calibration = new OceanCalibration(ClimateFixtures.Config().Ocean);
        var flat = new RegionMaps((_, _) => new IntDataMap2D { Data = new int[40 * 40], Size = 40, TopLeftPadding = 4, BottomRightPadding = 4 },
            () => null, ClimateFixtures.RegionSize / LandformHeights.PixelSize, 4);
        var cells = new StaticMap(ClimateFixtures.Config().Map, climate, new SeaShares(ocean, calibration), new LandformHeights(flat, () => null, ocean, 110, 256),
            latitude, () => calibration.SeaFrom);
        return new ClimateMap(cells, new Seasons(ClimateFixtures.Config().Seasons), climate, latitude, () => HoursPerYear / HoursPerDay, () => null);
    }

    public static OceanBasins Basins(long seed, string landcover = "0.3") =>
        new(ClimateFixtures.Ocean(seed, landcover), new OceanCalibration(ClimateFixtures.Config().Ocean), Config().Currents);

}
