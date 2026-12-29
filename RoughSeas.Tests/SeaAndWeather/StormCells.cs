using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

/// <summary>A thunderstorm's cell standing still, that rains from its first hour to its second and has rained out by its third.</summary>
internal static class StormCells
{
    public const double RadiusMetres = 5000;
    public const double RainsFrom = 1;
    public const double CutAt = 2;
    public const double EndsAt = 3;
    public const double DownpourMmPerHour = 80;

    private const double FuelRadiusMetres = 12000;
    private const double TopMetres = 10000;

    /// <summary>One of them as a storm of its own.</summary>
    public static Storm Storm(ConvectiveCell cell, int seed = 0) =>
        RoughSeas.SeaAndWeather.Storm.From(new CellChain((seed, 0, 0, 0), BornHours: 0, [cell]), Fixtures.Config().Convection.Merging, Fixtures.BlockMetres);

    /// <param name="gustMps">How fast its gust front blows as it leaves its rain.</param>
    public static ConvectiveCell Cell(double x = 0, double z = 0, double peakMmPerHour = DownpourMmPerHour, double gustMps = 0, double chillKelvin = 0,
        double strikesPerMinute = 0) =>
        new(x, z, StartHours: 0, VelocityX: 0, VelocityZ: 0, RadiusMetres, FuelRadiusMetres, RainsFrom, CutAt, EndsAt, peakMmPerHour,
            GustConstant: gustMps * Math.Cbrt(RadiusMetres), GustDepthMetres: 0, chillKelvin, strikesPerMinute, TopMetres, StabilisesKelvin: 0);
}
