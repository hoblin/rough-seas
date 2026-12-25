using System;

namespace RoughSeas.Climate;

[ReliesOn("Vintagestory.API.Common.Climate", "GetScaledAdjustedTemperatureFloat", "lowers the temperature one map step, 60/255 °C, for every 1.5 blocks above the sea")]
public class ClimateMap(StaticMap map, Seasons seasons, WorldClimate climate, Func<double, double> latitude, Func<double> daysPerYear, Func<float?> seasonOverride)
{
    public const double CelsiusPerBlock = 60 / 255.0 / 1.5;

    public StaticMap Static => map;

    public Seasons Seasons => seasons;

    public float? SeasonOverride => seasonOverride();

    public double YearRel(double totalDays)
    {
        var year = totalDays / daysPerYear();
        return year - Math.Floor(year);
    }

    public double SeaSurfaceCelsius(double x, double z, double totalDays)
    {
        var mean = climate.At(x, z).Celsius;
        return Math.Max(seasons.FreezingCelsius, mean + seasons.Sea(latitude(z), YearRel(totalDays), seasonOverride()));
    }

    public double UsualCelsius(ClimateCell cell, double yearRel) => cell.Celsius - cell.GroundBlocks * CelsiusPerBlock + SwingCelsius(cell, yearRel);

    public double SwingCelsius(ClimateCell cell, double yearRel) => seasons.Air(cell.Latitude, yearRel, seasonOverride(), cell.SeaShare, cell.Celsius);
}
