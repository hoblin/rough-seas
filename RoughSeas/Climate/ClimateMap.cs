using System;

namespace RoughSeas.Climate;

[ReliesOn("Vintagestory.API.Common.Climate", "GetScaledAdjustedTemperatureFloat", "lowers the temperature one map step, 60/255 °C, for every 1.5 blocks above the sea, and holds it within −20 to 40 °C on the server")]
public class ClimateMap(StaticMap map, Seasons seasons, WorldClimate climate, Func<double, double> latitude, Func<double> daysPerYear, Func<float?> seasonOverride)
{
    public const double CelsiusPerBlock = 60 / 255.0 / 1.5;
    private const double ColdestWorldgenCelsius = -20;
    private const double WarmestWorldgenCelsius = 40;

    public StaticMap Static => map;

    public Seasons Seasons => seasons;

    public float? SeasonOverride => seasonOverride();

    public double YearRel(double totalDays)
    {
        var year = totalDays / daysPerYear();
        return year - Math.Floor(year);
    }

    public double SeaSurfaceCelsius(double x, double z, double totalDays) =>
        climate.At(x, z).Celsius + seasons.Sea(latitude(z), YearRel(totalDays), seasonOverride());

    public double UsualCelsius(ClimateCell cell, double yearRel) =>
        Math.Clamp(cell.Celsius - cell.GroundBlocks * CelsiusPerBlock, ColdestWorldgenCelsius, WarmestWorldgenCelsius) + SwingCelsius(cell, yearRel);

    public double LandCelsius(double cellCelsius, double latitude, double yearRel) => cellCelsius + seasons.Land(latitude, yearRel, seasonOverride());

    public double WaterCelsius(double cellCelsius, double latitude, double yearRel) => cellCelsius + seasons.Sea(latitude, yearRel, seasonOverride());

    public double AirCelsius(double cellCelsius, double latitude, double yearRel, double seaShare) =>
        cellCelsius + seasons.Air(latitude, yearRel, seasonOverride(), seaShare);

    public double LandOverSeaCelsius(double latitude, double yearRel) => LandCelsius(0, latitude, yearRel) - WaterCelsius(0, latitude, yearRel);

    public Sunshine Sun(double latitude, double totalDays) => seasons.Sun(latitude, YearRel(totalDays), totalDays - Math.Floor(totalDays), seasonOverride());

    public double SwingCelsius(ClimateCell cell, double yearRel) => seasons.Air(cell.Latitude, yearRel, seasonOverride(), cell.SeaShare);
}
