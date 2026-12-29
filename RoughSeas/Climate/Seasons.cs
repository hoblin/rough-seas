using System;
using System.Linq;
using Vintagestory.API.MathTools;

namespace RoughSeas.Climate;

/// <summary>The sun over a place: now, W/m², its mean over the day, and how much of the day is dark.</summary>
public readonly record struct Sunshine(double Watts, double MeanWatts, double DarkShare);

/// <summary>
/// The swing of the seasons round a place's yearly mean: vanilla's on land; on the sea the sun's yearly swing times the
/// sea's measured gain, late by its measured lag; a place's air between the two by its share of sea. Lags are shares of the
/// year, so they keep to the game's calendar.
/// </summary>
[ReliesOn("Vintagestory.GameContent.ModTemperature", "updateTemperature",
    "adds |latitude|·65·(Smootherstep(distance from mid-January, mid-July south of the equator, or the season override, over half a year) − ½) to the worldgen temperature")]
[ReliesOn("Vintagestory.GameContent.SurvivalCoreSystem", "GetSolarSphericalCoords", "turns the sun's declination by −23.44°·cos(2π(yearRel + 10/365)), the shortest day 10 days before the year starts")]
public class Seasons
{
    private const double VanillaRangePerLatitude = 65;
    private const double NorthernColdestMonth = 0.5;
    private const double SouthernColdestMonth = 6.5;
    private const double MonthsPerYear = 12;
    private const double LongestDayYearRel = 0.5 - 10 / 365.0;
    private const int DaysSampled = 365;

    private readonly SeasonsConfig config;
    private readonly double[] sunSwings;

    public Seasons(SeasonsConfig config)
    {
        this.config = config;
        sunSwings = Enumerable.Range(0, 91).Select(degrees => SunSwing(degrees * GameMath.DEG2RAD_DOUBLE)).ToArray();
    }

    public double Land(double latitude, double yearRel, float? seasonOverride)
    {
        var coldest = seasonOverride != null || latitude > 0 ? NorthernColdestMonth : SouthernColdestMonth;
        var month = (seasonOverride ?? yearRel) * MonthsPerYear;
        var shape = GameMath.Smootherstep(Math.Abs(GameMath.CyclicValueDistance(coldest, month, MonthsPerYear) / (MonthsPerYear / 2)));
        return Math.Abs(latitude) * VanillaRangePerLatitude * (shape - 0.5);
    }

    public double Sea(double latitude, double yearRel, float? seasonOverride)
    {
        var warmest = LongestDayYearRel + config.SeaLagDays / config.DaysPerRealYear + (seasonOverride == null && latitude < 0 ? 0.5 : 0);
        return config.SeaGainCelsiusPerKilowatt * SunSwingAt(latitude) * Math.Cos(2 * Math.PI * ((seasonOverride ?? yearRel) - warmest));
    }

    public double Air(double latitude, double yearRel, float? seasonOverride, double seaShare) =>
        Land(latitude, yearRel, seasonOverride) + Correction(latitude, yearRel, seasonOverride, seaShare);

    public double Correction(double latitude, double yearRel, float? seasonOverride, double seaShare) =>
        seaShare * (Sea(latitude, yearRel, seasonOverride) - Land(latitude, yearRel, seasonOverride));

    /// <summary>The sun above the air, highest at noon; a season override gives both hemispheres its season, as vanilla's does.</summary>
    public Sunshine Sun(double latitude, double yearRel, double dayRel, float? seasonOverride)
    {
        var summer = Math.Cos(2 * Math.PI * ((seasonOverride ?? yearRel) - LongestDayYearRel)) * (seasonOverride != null && latitude < 0 ? -1 : 1);
        var (north, declination) = (latitude * Math.PI / 2, config.AxialTiltDegrees * GameMath.DEG2RAD_DOUBLE * summer);
        var height = Math.Sin(north) * Math.Sin(declination) - Math.Cos(north) * Math.Cos(declination) * Math.Cos(2 * Math.PI * dayRel);
        return new Sunshine(config.SolarConstantWattsPerSquareMetre * Math.Max(0, height), DailySun(north, declination), 1 - Sunset(north, declination) / Math.PI);
    }

    private double SunSwingAt(double latitude)
    {
        var degrees = Math.Min(90, Math.Abs(latitude) * 90);
        var below = (int)Math.Floor(degrees);
        var above = Math.Min(90, below + 1);
        return sunSwings[below] + (sunSwings[above] - sunSwings[below]) * (degrees - below);
    }

    private double SunSwing(double latitude)
    {
        double along = 0, across = 0;
        for (var day = 0; day < DaysSampled; day++)
        {
            var phase = 2 * Math.PI * day / DaysSampled;
            var sun = DailySun(latitude, config.AxialTiltDegrees * GameMath.DEG2RAD_DOUBLE * Math.Sin(phase));
            along += sun * Math.Sin(phase);
            across += sun * Math.Cos(phase);
        }
        return 2 * Math.Sqrt(along * along + across * across) / DaysSampled / 1000;
    }

    /// <summary>The sun's angle from noon when it sets.</summary>
    private static double Sunset(double latitude, double declination) => Math.Acos(Math.Clamp(-Math.Tan(latitude) * Math.Tan(declination), -1, 1));

    private double DailySun(double latitude, double declination)
    {
        var sunset = Sunset(latitude, declination);
        return config.SolarConstantWattsPerSquareMetre / Math.PI
            * (sunset * Math.Sin(latitude) * Math.Sin(declination) + Math.Cos(latitude) * Math.Cos(declination) * Math.Sin(sunset));
    }
}
