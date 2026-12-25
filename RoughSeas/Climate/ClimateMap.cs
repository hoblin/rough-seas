using System;

namespace RoughSeas.Climate;

[ReliesOn("Vintagestory.API.Common.Climate", "GetScaledAdjustedTemperatureFloat", "cools the map's temperature by a sixtieth of 255 map steps for every 1.5 blocks above the sea")]
public class ClimateMap(StaticMap map, Seasons seasons, Func<double> daysPerYear, Func<float?> seasonOverride)
{
    private const double CelsiusPerBlock = 60 / 255.0 / 1.5;

    public StaticMap Static => map;

    public Seasons Seasons => seasons;

    public float? SeasonOverride => seasonOverride();

    public double YearRel(double totalDays)
    {
        var year = totalDays / daysPerYear();
        return year - Math.Floor(year);
    }

    public double SeaSurfaceCelsius(double x, double z, double totalDays) =>
        map.Climate.At(x, z).Celsius + seasons.Sea(map.Latitude(z), YearRel(totalDays), seasonOverride());

    public double UsualCelsius(ClimateCell cell, double yearRel) =>
        cell.Celsius - cell.GroundMetres * CelsiusPerBlock + seasons.Air(cell.Latitude, yearRel, seasonOverride(), cell.Maritime);

    public double SwingCelsius(ClimateCell cell, double yearRel) => seasons.Air(cell.Latitude, yearRel, seasonOverride(), cell.Maritime);
}
