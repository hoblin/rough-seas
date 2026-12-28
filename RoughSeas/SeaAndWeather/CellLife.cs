using System;
using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// A chain's whole life from its seed: each cell grows on the food where it stands, and its gust front sets off a
/// daughter where the air it lifts reaches its level of free convection, until no food is left.
/// </summary>
public class CellLife(ConvectionConfig config, AirConfig air, Globe globe, Convection convection)
{
    private const double SecondsPerHour = 3600;
    private const double WaterDensity = 1000;
    private const double MillimetresPerMetre = 1000;
    private const double MetresPerKm = 1000;
    private const double TraceHours = 0.5;

    /// <summary>The farthest from its middle a cell's rain, gust front or chill reaches: the fuel radius of the tallest cell the column allows, and its footprint beyond.</summary>
    public double WidestReachMetres { get; } = Widest(config, air, convection.Column);

    private static double Widest(ConvectionConfig config, AirConfig air, Column column)
    {
        var radius = config.Column.TopMetres / config.AspectRatio / 2;
        var surface = air.SurfacePascals;
        var spread = Math.Sqrt((surface - column.Pascals(surface, config.WarmestCelsius, config.Column.TopMetres))
                               / (surface - column.Pascals(surface, config.WarmestCelsius, air.BoundaryLayerMetres)));
        return radius * spread + ConvectiveCell.FootprintRadii * radius;
    }

    /// <summary>How far off the path its seed's steering wind traces a chain's cells may stand at an age: the steps its daughters take.</summary>
    public double BandMetres(double ageHours) => config.PropagationMps * ageHours * SecondsPerHour;

    /// <summary>The wind a chain here moves with, blocks an hour.</summary>
    public (double X, double Z) SteeringBlocks(double x, double z, double hours)
    {
        var (steerX, steerZ) = convection.Steering(x, z, hours);
        return (globe.Blocks(steerX * SecondsPerHour), globe.Blocks(steerZ * SecondsPerHour));
    }

    /// <summary>Where the steering wind carries a place from one hour to another, earlier or later, step by step.</summary>
    public SteeringPath Trace(double x, double z, double fromHours, double toHours)
    {
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(toHours - fromHours) / TraceHours));
        var step = (toHours - fromHours) / steps;
        var points = new (double Hours, double X, double Z)[steps + 1];
        points[0] = (fromHours, x, z);
        for (var i = 1; i <= steps; i++)
        {
            var hours = fromHours + (i - 1) * step;
            var (firstX, firstZ) = SteeringBlocks(x, z, hours);
            var (midX, midZ) = SteeringBlocks(x + firstX * step / 2, z + firstZ * step / 2, hours + step / 2);
            (x, z) = (x + midX * step, z + midZ * step);
            points[i] = (hours + step, x, z);
        }
        return new SteeringPath(points);
    }

    /// <param name="renewal">
    /// The seed's draw against how many chains its square hosts in its slot: as many as the weather rebuilds, within the
    /// slot, the instability one chain takes from its own fuel area, for each fuel area the square holds (convective
    /// quasi-equilibrium, Arakawa and Schubert 1974). The square's n-th chain draws from n to n + 1.
    /// </param>
    /// <param name="kept">
    /// The draw that keeps a chain of several cells once its first has found the weather rebuilt for it: its daughters
    /// spend fuel areas of their own, so it is kept only by the share its first cell spends of all its cells spend.
    /// </param>
    /// <returns>The chain, if it grows, and how many chains a square holding food like the seed's hosts in a slot.</returns>
    public (CellChain? Chain, double Hosts) Live((int X, int Z, long Slot, int Index) key, double x, double z, double bornHours, double calmRadians,
        double renewal, double kept)
    {
        var cells = new List<ConvectiveCell>();
        var (seedX, seedZ) = (x, z);
        SteeringPath? path = null;
        var (hours, lifted, hosts, spent) = (bornHours, 0.0, 0.0, 0.0);
        while (hours - bornHours < config.LongestLifeHours)
        {
            var food = convection.At(x, z, hours);
            var set = food.Triggered || (cells.Count > 0 && food.Sounding.Deep && lifted >= food.Sounding.LfcMetres);
            if (!set || !Rains(food)) break;
            var cell = Cell(food, x, z, hours);
            if (cells.Count == 0)
            {
                hosts = food.RebuildKelvinPerHour * config.SlotHours / cell.StabilisesKelvin * SeedArea / cell.FuelArea;
                if (renewal >= hosts) break;
            }
            path ??= Trace(seedX, seedZ, bornHours, bornHours + config.LongestLifeHours);
            if (cell.EndHours - bornHours > config.LongestLifeHours || !WithinBand(cell, path, bornHours)) break;
            cells.Add(cell);
            spent += cell.Spends;
            if (kept >= cells[0].Spends / spent) return (null, hosts);
            lifted = cell.GustDepthMetres;
            var shear = Math.Sqrt(food.ShearX * food.ShearX + food.ShearZ * food.ShearZ);
            var (towardX, towardZ) = shear > config.CalmShearMps ? (food.ShearX / shear, food.ShearZ / shear) : (Math.Cos(calmRadians), Math.Sin(calmRadians));
            var (cutX, cutZ) = cell.At(cell.CutHours);
            var jump = globe.Blocks(cell.FuelMetres);
            (x, z, hours) = (cutX + towardX * jump, cutZ + towardZ * jump, cell.CutHours);
        }
        return (cells.Count > 0 ? new CellChain(key, bornHours, [.. cells]) : null, hosts);
    }

    private bool WithinBand(ConvectiveCell cell, SteeringPath path, double bornHours)
    {
        bool Within(double hours)
        {
            var (x, z) = cell.At(hours);
            var (pathX, pathZ) = path.At(hours);
            return globe.Metres(Math.Sqrt((x - pathX) * (x - pathX) + (z - pathZ) * (z - pathZ))) <= BandMetres(hours - bornHours) + 1;
        }
        return Within(cell.StartHours) && Within(cell.EndHours);
    }

    private double SeedArea => config.SeedKm * config.SeedKm * 1e6;

    /// <summary>Whether its cloud is a cell of its own: deep convection, deep enough to rain.</summary>
    private bool Rains(Food food) =>
        food.Sounding.LclPascals - food.Sounding.ElPascals > config.DeepPascals
        && food.Sounding.ElMetres - food.Sounding.LclMetres >= config.RainOnset.Metres(food.SeaShare);

    public ConvectiveCell Cell(Food food, double x, double z, double hours)
    {
        var sounding = food.Sounding;
        var depth = sounding.ElMetres - sounding.LclMetres;
        var radius = depth / config.AspectRatio / 2;
        var updraft = config.UpdraftShare * Math.Sqrt(2 * sounding.Cape);
        var risen = hours + 2 * depth / updraft / SecondsPerHour;
        var falls = (sounding.LclMetres + sounding.ElMetres) / 2 / config.DropMps / SecondsPerHour;
        var rain = risen + falls;

        var cloudPascals = sounding.LclPascals - sounding.ElPascals;
        var layerPascals = sounding.SurfacePascals - convection.Column.Pascals(sounding.SurfacePascals, food.ColumnCelsius, air.BoundaryLayerMetres);
        var fuel = radius * Math.Sqrt(cloudPascals / layerPascals);

        var kelvin = Moisture.Kelvin + sounding.ParcelCelsius;
        var cold = sounding.DowndraftKelvin;
        var downburst = config.DowndraftShare * Math.Sqrt(2 * sounding.Dcape);
        var gust = Math.Cbrt(config.GustFront.SpeedConstant * radius * radius * downburst * Moisture.Gravity * cold / kelvin);
        var cut = gust > 0 ? rain + (Math.Pow(fuel, 4.0 / 3) - Math.Pow(radius, 4.0 / 3)) / (4.0 / 3 * gust) / SecondsPerHour : rain + falls;
        var end = cut + falls;
        var gustDepth = gust > 0 ? config.GustFront.DepthConstant * Math.Cbrt(kelvin / (Moisture.Gravity * cold) * Math.Pow(downburst * radius * radius / fuel, 2)) : 0;

        var rained = config.PrecipitationEfficiency * food.Humidity * cloudPascals / (WaterDensity * Moisture.Gravity) * MillimetresPerMetre;
        var flashes = sounding.TopCelsius < 0
            ? config.Lightning.PerMinute(sounding.ElMetres / MetresPerKm, food.SeaShare)
              * config.Lightning.GroundShare((sounding.ElMetres - sounding.FreezingMetres) / MetresPerKm)
            : 0;

        return new ConvectiveCell(x, z, hours, globe.Blocks(food.SteerX * SecondsPerHour), globe.Blocks(food.SteerZ * SecondsPerHour), radius, fuel,
            rain, cut, end, rained / (cut - rain + (end - cut) / 2), gust, gustDepth, cold, flashes, sounding.ElMetres,
            Moisture.LatentHeat * config.PrecipitationEfficiency * food.Humidity * layerPascals / (Moisture.SpecificHeat * cloudPascals));
    }
}
