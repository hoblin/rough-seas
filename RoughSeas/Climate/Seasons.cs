using System;
using Vintagestory.API.MathTools;

namespace RoughSeas.Climate;

[ReliesOn("Vintagestory.GameContent.ModTemperature", "updateTemperature",
    "adds |latitude|·65·(Smootherstep(distance from mid-January, mid-July south of the equator, or the season override, over half a year) − ½) to the worldgen temperature")]
public class Seasons(SeasonsConfig config)
{
    private const double VanillaRangePerLatitude = 65;
    private const double NorthernColdestMonth = 0.5;
    private const double SouthernColdestMonth = 6.5;
    private const double MonthsPerYear = 12;

    private readonly double seaLagYears = config.SeaLagDays / config.DaysPerRealYear;

    public double Land(double latitude, double yearRel, float? seasonOverride) =>
        Math.Abs(latitude) * VanillaRangePerLatitude * (Shape(latitude, yearRel, seasonOverride) - 0.5);

    public double Sea(double latitude, double yearRel, float? seasonOverride) =>
        config.SeaGainRatio * Land(latitude, seasonOverride == null ? yearRel - seaLagYears : yearRel, seasonOverride == null ? null : seasonOverride - (float)seaLagYears);

    public double Air(double latitude, double yearRel, float? seasonOverride, double maritime) =>
        Land(latitude, yearRel, seasonOverride) + maritime * (Sea(latitude, yearRel, seasonOverride) - Land(latitude, yearRel, seasonOverride));

    private static double Shape(double latitude, double yearRel, float? seasonOverride)
    {
        var coldest = seasonOverride != null || latitude > 0 ? NorthernColdestMonth : SouthernColdestMonth;
        var month = (seasonOverride ?? yearRel) * MonthsPerYear;
        return GameMath.Smootherstep(Math.Abs(GameMath.CyclicValueDistance(coldest, month, MonthsPerYear) / (MonthsPerYear / 2)));
    }
}
