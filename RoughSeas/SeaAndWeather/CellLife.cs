using System;
using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// A storm's whole life from its seed: each cell grows on the food where it stands, and its gust front sets off a
/// daughter where the air it lifts reaches its level of free convection, until no food is left.
/// </summary>
public class CellLife(ConvectionConfig config, AirConfig air, Globe globe, Convection convection)
{
    private const double SecondsPerHour = 3600;
    private const double WaterDensity = 1000;
    private const double MillimetresPerMetre = 1000;
    private const double MetresPerKm = 1000;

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

    /// <param name="renewal">
    /// The seed's draw against how many storms its square hosts in its slot: as many as the weather rebuilds, within the
    /// slot, the instability one storm takes from its own fuel area, for each fuel area the square holds (convective
    /// quasi-equilibrium, Arakawa and Schubert 1974). The square's n-th storm draws from n to n + 1.
    /// </param>
    public ConvectiveStorm? Live((int X, int Z, long Slot, int Index) key, double x, double z, double bornHours, double calmRadians, double renewal)
    {
        var cells = new List<ConvectiveCell>();
        var (seedX, seedZ) = (x, z);
        var (hours, lifted) = (bornHours, 0.0);
        while (hours - bornHours < config.LongestLifeHours
               && globe.Metres(Math.Sqrt((x - seedX) * (x - seedX) + (z - seedZ) * (z - seedZ))) <= config.FastestMps * (hours - bornHours) * SecondsPerHour)
        {
            var food = convection.At(x, z, hours);
            var set = food.Triggered || (cells.Count > 0 && food.Sounding.Deep && lifted >= food.Sounding.LfcMetres);
            if (!set) break;
            var cell = Cell(food, x, z, hours);
            if (cells.Count == 0 && renewal >= food.RebuildKelvinPerHour * config.SlotHours / cell.StabilisesKelvin * SeedArea / cell.FuelArea) break;
            cells.Add(cell);
            lifted = cell.GustDepthMetres;
            var shear = Math.Sqrt(food.ShearX * food.ShearX + food.ShearZ * food.ShearZ);
            var (towardX, towardZ) = shear > config.CalmShearMps ? (food.ShearX / shear, food.ShearZ / shear) : (Math.Cos(calmRadians), Math.Sin(calmRadians));
            var (cutX, cutZ) = cell.At(cell.CutHours);
            var jump = globe.Blocks(cell.FuelMetres);
            (x, z, hours) = (cutX + towardX * jump, cutZ + towardZ * jump, cell.CutHours);
        }
        return cells.Count > 0 ? new ConvectiveStorm(key, bornHours, [.. cells]) : null;
    }

    private double SeedArea => config.SeedKm * config.SeedKm * 1e6;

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

        var (steerX, steerZ) = (food.SteerX, food.SteerZ);
        var speed = Math.Sqrt(steerX * steerX + steerZ * steerZ);
        if (speed > config.FastestMps) (steerX, steerZ) = (steerX * config.FastestMps / speed, steerZ * config.FastestMps / speed);
        return new ConvectiveCell(x, z, hours, globe.Blocks(steerX * SecondsPerHour), globe.Blocks(steerZ * SecondsPerHour), radius, fuel,
            rain, cut, end, rained / (cut - rain + (end - cut) / 2), gust, gustDepth, cold, flashes, sounding.ElMetres,
            Moisture.LatentHeat * config.PrecipitationEfficiency * food.Humidity * layerPascals / (Moisture.SpecificHeat * cloudPascals));
    }
}
