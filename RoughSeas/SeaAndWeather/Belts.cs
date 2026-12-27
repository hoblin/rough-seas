using System;
using System.Collections.Concurrent;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

public readonly record struct Belt(double[] Pascals, double[] SurfaceMps, double HadleyDegrees);

public class Belts(BeltsConfig config, LowsConfig lows, Globe globe, ZonalClimate zonal, double hoursPerDay, double airDensity)
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;
    private const double RowDegrees = 5;
    private const int Rows = 19;
    private const int TorqueSteps = 60;

    private readonly ConcurrentDictionary<long, (Belt North, Belt South)> days = new(Environment.ProcessorCount, 0);

    public double Pascals(double degrees, double hours) => Row(Day(hours, degrees >= 0).Pascals, degrees);

    public double SurfaceMps(double degrees, double hours) => Row(Day(hours, degrees >= 0).SurfaceMps, degrees);

    public double HadleyDegrees(double degrees, double hours) => Day(hours, degrees >= 0).HadleyDegrees;

    public void Forget() => days.Clear();

    private Belt Day(double hours, bool north)
    {
        var day = (long)Math.Floor(hours / hoursPerDay);
        var belts = days.GetOrAdd(day, static (key, field) => field.Build(key), this);
        return north ? belts.North : belts.South;
    }

    private (Belt North, Belt South) Build(long day)
    {
        var hours = day * hoursPerDay;
        var (north, northMean) = Hemisphere(true, hours);
        var (south, southMean) = Hemisphere(false, hours);
        var mean = (northMean + southMean) / 2;
        return (north with { Pascals = north.Pascals.Select(p => p - mean).ToArray() }, south with { Pascals = south.Pascals.Select(p => p - mean).ToArray() });
    }

    private (Belt Belt, double MeanPascals) Hemisphere(bool north, double hours)
    {
        var profile = zonal.Profile(north, hours);
        var hadley = zonal.HadleyDegrees(north, hours);
        var radius = zonal.PlanetRadiusMetres;
        var rowMetres = RowDegrees * Math.PI / 180 * radius;
        var eddies = new double[Rows];
        var thermalWinds = new double[Rows];
        for (var row = 1; row < Rows - 1; row++)
        {
            var gradient = Math.Abs(profile[row + 1] - profile[row - 1]) / (2 * rowMetres);
            var coriolis = 2 * Globe.RotationPerSecond * Math.Sin(row * RowDegrees * Math.PI / 180);
            var kelvin = Kelvin + profile[row];
            eddies[row] = Eady.GrowthPerSecond(gradient, kelvin, coriolis, (lows.WavelengthKm.Min + lows.WavelengthKm.Max) / 2 * 1000, lows.BuoyancyFrequency, lows.TropopauseMetres);
            thermalWinds[row] = Gravity * config.TropopauseMetres * gradient / (coriolis * kelvin);
        }
        var strongest = Array.IndexOf(eddies, eddies.Max());
        var westerlies = eddies.Select((eddy, row) => eddies[strongest] > 0 ? config.SurfaceShareOfUpperWind * thermalWinds[row] * eddy / eddies[strongest] : 0).ToArray();
        var trades = Enumerable.Range(0, Rows).Select(row => Trade(row * RowDegrees, hadley)).ToArray();
        var tradeStrength = Balance(westerlies, trades);
        var surface = westerlies.Zip(trades, (w, t) => w - tradeStrength * t).ToArray();

        var pascals = new double[Rows];
        double weighed = 0, weights = 0;
        for (var row = 1; row < Rows; row++)
        {
            var (from, to) = (row - 1, row);
            var middle = (from + to) / 2.0 * RowDegrees * Math.PI / 180;
            var coriolis = 2 * Globe.RotationPerSecond * Math.Sin(middle);
            var free = (surface[from] + surface[to]) / 2 / lows.Surface.SeaRatio;
            pascals[to] = pascals[from] - airDensity * coriolis * free * rowMetres;
        }
        for (var row = 0; row < Rows; row++)
        {
            var weight = Math.Cos(row * RowDegrees * Math.PI / 180) * (row is 0 or Rows - 1 ? 0.5 : 1);
            weighed += weight * pascals[row];
            weights += weight;
        }
        return (new Belt(pascals, surface, hadley), weighed / weights);
    }

    private static double Trade(double degrees, double hadley) =>
        degrees < hadley ? Math.Sin(degrees * Math.PI / 180) * Math.Sin(Math.PI * degrees / hadley) : 0;

    private static double Balance(double[] westerlies, double[] trades)
    {
        double Torque(double strength)
        {
            double sum = 0;
            for (var step = 0; step <= TorqueSteps; step++)
            {
                var degrees = 90.0 * step / TorqueSteps;
                var wind = Row(westerlies, degrees) - strength * Row(trades, degrees);
                var cos = Math.Cos(degrees * Math.PI / 180);
                sum += Math.Abs(wind) * wind * cos * cos * (step is 0 or TorqueSteps ? 0.5 : 1);
            }
            return sum;
        }

        if (westerlies.Max() <= 0 || trades.Max() <= 0) return 0;
        double low = 0, high = 1;
        while (Torque(high) > 0 && high < 1e6) high *= 2;
        for (var i = 0; i < 60; i++)
        {
            var middle = (low + high) / 2;
            if (Torque(middle) > 0) low = middle;
            else high = middle;
        }
        return (low + high) / 2;
    }

    private static double Row(double[] rows, double degrees)
    {
        var at = Math.Clamp(Math.Abs(degrees) / RowDegrees, 0, Rows - 1);
        var row = Math.Min((int)Math.Floor(at), Rows - 2);
        var t = at - row;
        var before = rows[Math.Max(0, row - 1)];
        var after = rows[Math.Min(Rows - 1, row + 2)];
        return NodeGrid.CatmullRom(row == 0 ? rows[1] : before, rows[row], rows[row + 1], row + 2 > Rows - 1 ? 2 * rows[Rows - 1] - rows[Rows - 2] : after, t);
    }
}
