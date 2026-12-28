using System;
using System.Collections.Concurrent;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

public class ZonalClimate
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;
    public const double RowDegrees = 5;
    public const int Rows = 19;

    private readonly BeltsConfig config;
    private readonly Globe globe;
    private readonly Func<double, double, double, double> seasonalCelsius;
    private readonly double hoursPerDay;
    private readonly double polarEquatorBlocks;
    private readonly double[] sampleXs;
    private readonly double?[] northZs;
    private readonly double?[] southZs;
    private readonly ConcurrentDictionary<(bool North, long Day), double[]> profiles = new(Environment.ProcessorCount, 0);

    public ZonalClimate(BeltsConfig config, Globe globe, Func<double, double, double, double> seasonalCelsius, double hoursPerDay, double mapSizeX, double centreZ,
        double polarEquatorBlocks)
    {
        this.config = config;
        this.globe = globe;
        this.seasonalCelsius = seasonalCelsius;
        this.hoursPerDay = hoursPerDay;
        this.polarEquatorBlocks = polarEquatorBlocks;
        sampleXs = Enumerable.Range(0, config.SamplesAlongLatitude).Select(i => (i + 0.5) * mapSizeX / config.SamplesAlongLatitude).ToArray();
        var zs = Enumerable.Range(0, (int)(4 * polarEquatorBlocks / config.RowSearchBlocks) + 1).Select(i => centreZ - 2 * polarEquatorBlocks + i * config.RowSearchBlocks).ToArray();
        northZs = Enumerable.Range(0, Rows).Select(row => Nearest(zs, centreZ, row * RowDegrees)).ToArray();
        southZs = Enumerable.Range(0, Rows).Select(row => Nearest(zs, centreZ, -row * RowDegrees)).ToArray();
    }

    public double PlanetRadiusMetres => 2 * globe.Metres(polarEquatorBlocks) / Math.PI;

    public double[] Profile(bool north, double hours)
    {
        var day = (long)Math.Floor(hours / hoursPerDay);
        return profiles.GetOrAdd((north, day), static (key, zonal) => zonal.Read(key.North, key.Day), this);
    }

    public double CelsiusAt(bool north, double degrees, double hours)
    {
        var profile = Profile(north, hours);
        var at = Math.Clamp(Math.Abs(degrees) / RowDegrees, 0, Rows - 1);
        var row = Math.Min((int)at, Rows - 2);
        return profile[row] + (profile[row + 1] - profile[row]) * (at - row);
    }

    public double HadleyDegrees(bool north, double hours)
    {
        var profile = Profile(north, hours);
        var contrast = profile[0] - profile[Rows - 1];
        if (contrast <= 0) return 0;
        double weighed = 0, weights = 0;
        for (var row = 0; row < Rows; row++)
        {
            var weight = Math.Cos(row * RowDegrees * Math.PI / 180) * (row is 0 or Rows - 1 ? 0.5 : 1);
            weighed += weight * (profile[row] + Kelvin);
            weights += weight;
        }
        var mean = weighed / weights;
        var width = Math.Sqrt(5 * Gravity * config.HadleyDepthMetres * contrast / (3 * Globe.RotationPerSecond * Globe.RotationPerSecond * mean));
        return Math.Min(90, width / PlanetRadiusMetres * 180 / Math.PI);
    }

    /// <summary>
    /// The temperature of the sea air whose convection holds the tropics' upper air over a latitude: the tropics' mean, or the
    /// latitude's own where that is warmer, since convection there warms the air above it to its own adiabat.
    /// </summary>
    public double ConvectingCelsius(double degrees, double hours) => Math.Max(TropicalCelsius(hours), CelsiusAt(degrees >= 0, degrees, hours));

    /// <summary>The tropics' mean temperature: over both hemispheres inside the Hadley cell, by their area.</summary>
    public double TropicalCelsius(double hours)
    {
        double weighed = 0, weights = 0;
        foreach (var north in new[] { true, false })
        {
            var profile = Profile(north, hours);
            var hadley = HadleyDegrees(north, hours);
            for (var row = 0; row < Rows; row++)
            {
                var weight = InsideHadley(row, hadley);
                if (weight == 0) break;
                weighed += weight * profile[row];
                weights += weight;
            }
        }
        return weighed / weights;
    }

    /// <summary>A row's area inside a Hadley cell that reaches this far, relative to a full row at the equator.</summary>
    public static double InsideHadley(int row, double hadleyDegrees) =>
        Math.Cos(row * RowDegrees * Math.PI / 180) * (row == 0 ? 0.5 : Math.Clamp(hadleyDegrees / RowDegrees - row + 0.5, 0, 1));

    public void Forget() => profiles.Clear();

    private double[] Read(bool north, long day)
    {
        var rows = north ? northZs : southZs;
        var hours = day * hoursPerDay;
        return rows.Select(z => z is { } row ? sampleXs.Average(x => seasonalCelsius(x, row, hours)) : double.NaN).ToArray();
    }

    private double? Nearest(double[] zs, double centreZ, double degrees)
    {
        var best = zs.Where(z => Math.Abs(globe.Degrees(z) - degrees) <= config.RowSearchBlocks * 90 / polarEquatorBlocks)
            .OrderBy(z => Math.Abs(globe.Degrees(z) - degrees)).ThenBy(z => Math.Abs(z - centreZ)).Cast<double?>().FirstOrDefault();
        return best;
    }
}
