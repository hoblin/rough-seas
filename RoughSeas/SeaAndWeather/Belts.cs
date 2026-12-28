using System;
using System.Collections.Concurrent;
using System.Linq;
using Vintagestory.API.MathTools;

namespace RoughSeas.SeaAndWeather;

public readonly record struct Belt(double[] Pascals, double[] SurfaceMps, double[] ShearMps, double HadleyDegrees);

public class Belts(BeltsConfig config, LowsConfig lows, BoundaryLayer layer, ZonalClimate zonal, double hoursPerDay, double airDensity)
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;
    private const double RowDegrees = ZonalClimate.RowDegrees;
    private const int Rows = ZonalClimate.Rows;
    private const int TorqueSteps = 60;

    private readonly ConcurrentDictionary<long, (Belt North, Belt South)> days = new(Environment.ProcessorCount, 0);

    public double Pascals(double degrees, double hours) => Row(Day(hours, degrees >= 0).Pascals, degrees);

    public double SurfaceMps(double degrees, double hours) => Row(Day(hours, degrees >= 0).SurfaceMps, degrees);

    /// <summary>The deep shear, 850 to 250 hPa: the thermal wind outside the Hadley cell, its upper branch over the trades inside.</summary>
    public double ShearMps(double degrees, double hours) => Row(Day(hours, degrees >= 0).ShearMps, degrees);

    public double HadleyDegrees(double degrees, double hours) => Day(hours, degrees >= 0).HadleyDegrees;

    /// <summary>The trades' mean wind at 10 m over the sea, by area over both hemispheres inside the Hadley cell.</summary>
    public double TradesMps(double hours)
    {
        double weighed = 0, weights = 0;
        foreach (var belt in new[] { Day(hours, true), Day(hours, false) })
        {
            for (var row = 0; row < Rows; row++)
            {
                var weight = ZonalClimate.InsideHadley(row, belt.HadleyDegrees);
                weighed += weight * Math.Abs(belt.SurfaceMps[row]);
                weights += weight;
            }
        }
        return weights > 0 ? weighed / weights : 0;
    }

    /// <summary>How far a latitude lies inside the Hadley cell, where the free troposphere holds almost no temperature gradient: 1 inside, 0 outside, blended over its edge.</summary>
    public double Tropics(double degrees, double hours) =>
        1 - GameMath.SmoothStep(Math.Clamp((Math.Abs(degrees) - HadleyDegrees(degrees, hours)) / config.WeakGradientEdgeDegrees, 0, 1));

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
        var rising = Math.Abs(ThermalEquatorDegrees(hours));
        var (north, northMean) = Hemisphere(true, hours, rising);
        var (south, southMean) = Hemisphere(false, hours, rising);
        var mean = (northMean + southMean) / 2;
        return (north with { Pascals = north.Pascals.Select(p => p - mean).ToArray() }, south with { Pascals = south.Pascals.Select(p => p - mean).ToArray() });
    }

    private (Belt Belt, double MeanPascals) Hemisphere(bool north, double hours, double risingDegrees)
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
        var westerlies = eddies.Select((eddy, row) => eddies[strongest] > 0 ? config.SurfaceShareOfUpperWind / (1 - config.SurfaceShareOfUpperWind) * thermalWinds[strongest] * eddy / eddies[strongest] : 0).ToArray();
        var trades = Enumerable.Range(0, Rows).Select(row => Trade(row * RowDegrees, hadley)).ToArray();
        var tradeStrength = Balance(westerlies, trades, AlongIsobars);
        var free = westerlies.Zip(trades, (w, t) => w - tradeStrength * t).ToArray();

        var pascals = new double[Rows];
        double weighed = 0, weights = 0;
        for (var row = 1; row < Rows; row++)
        {
            var (from, to) = (row - 1, row);
            var middle = (from + to) / 2.0 * RowDegrees * Math.PI / 180;
            var coriolis = 2 * Globe.RotationPerSecond * Math.Sin(middle);
            pascals[to] = pascals[from] - airDensity * coriolis * (free[from] + free[to]) / 2 * rowMetres;
        }
        for (var row = 0; row < Rows; row++)
        {
            var weight = Math.Cos(row * RowDegrees * Math.PI / 180) * (row is 0 or Rows - 1 ? 0.5 : 1);
            weighed += weight * pascals[row];
            weights += weight;
        }
        var shear = Shear(thermalWinds, free, hadley, risingDegrees);
        return (new Belt(pascals, free.Select((wind, row) => wind * AlongIsobars(row * RowDegrees, wind)).ToArray(), shear, hadley), weighed / weights);
    }

    private double[] Shear(double[] thermalWinds, double[] free, double hadley, double risingDegrees)
    {
        var deep = lows.WarmCore.ShearSpanMetres / config.TropopauseMetres;
        var jet = Row(thermalWinds, hadley) * deep;
        var edge = Conserving(hadley, risingDegrees);
        return Enumerable.Range(0, Rows).Select(row =>
        {
            var degrees = row * RowDegrees;
            var outside = Math.Clamp((degrees - hadley) / config.WeakGradientEdgeDegrees, 0, 1);
            var smooth = outside * outside * (3 - 2 * outside);
            var upper = edge > 0 ? jet * Conserving(Math.Min(degrees, hadley), risingDegrees) / edge : 0;
            return smooth * Math.Abs(thermalWinds[row] * deep) + (1 - smooth) * Math.Abs(upper - free[row]);
        }).ToArray();
    }

    private static double Conserving(double degrees, double risingDegrees)
    {
        var (here, rising) = (Math.Cos(degrees * Math.PI / 180), Math.Cos(risingDegrees * Math.PI / 180));
        return (rising * rising - here * here) / here;
    }

    private double ThermalEquatorDegrees(double hours)
    {
        var (north, south) = (zonal.Profile(true, hours), zonal.Profile(false, hours));
        var signed = Enumerable.Range(1 - Rows, 2 * Rows - 1).Select(row => (Degrees: row * RowDegrees, Celsius: row >= 0 ? north[row] : south[-row])).ToArray();
        var warmest = Array.IndexOf(signed, signed.MaxBy(entry => entry.Celsius));
        if (warmest <= 0 || warmest >= signed.Length - 1) return signed[warmest].Degrees;
        var (before, at, after) = (signed[warmest - 1].Celsius, signed[warmest].Celsius, signed[warmest + 1].Celsius);
        var bend = before - 2 * at + after;
        return signed[warmest].Degrees + (bend < 0 ? 0.5 * (before - after) / bend * RowDegrees : 0);
    }

    private static double Trade(double degrees, double hadley) =>
        degrees < hadley ? Math.Sin(degrees * Math.PI / 180) * Math.Sin(Math.PI * degrees / hadley) : 0;

    private double AlongIsobars(double degrees, double freeMps) => layer.AlongIsobars(1, Math.Abs(freeMps), 2 * Globe.RotationPerSecond * Math.Sin(degrees * Math.PI / 180));

    private static double Balance(double[] westerlies, double[] trades, Func<double, double, double> surfaceShare)
    {
        double Torque(double strength)
        {
            double sum = 0;
            for (var step = 0; step <= TorqueSteps; step++)
            {
                var degrees = 90.0 * step / TorqueSteps;
                var free = Row(westerlies, degrees) - strength * Row(trades, degrees);
                var wind = surfaceShare(degrees, free) * free;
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
