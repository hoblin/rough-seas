using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// A cell's whole life from its seed, on the food where it stands.
/// </summary>
public class CellLife(ConvectionConfig config, AirConfig air, Globe globe, Convection convection)
{
    private const double SecondsPerHour = 3600;
    private const double WaterDensity = 1000;
    private const double MillimetresPerMetre = 1000;
    private const double MetresPerKm = 1000;
    private const double SquareMetresPerSquareKm = 1e6;

    /// <summary>A parcel that speeds up as the root of its height takes this many times as long as it would at its top speed.</summary>
    private const double ClimbOverTopSpeed = 2;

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

    /// <summary>The wind a cell born here moves with, blocks an hour.</summary>
    public (double X, double Z) SteeringBlocks(double x, double z, double hours)
    {
        var (steerX, steerZ) = convection.Steering(x, z, hours);
        return (globe.Blocks(steerX * SecondsPerHour), globe.Blocks(steerZ * SecondsPerHour));
    }

    /// <param name="renewal">
    /// The seed's draw against how many storms its square hosts in its slot: as many as the weather rebuilds, within the
    /// slot, the instability one takes from its own fuel area, for each fuel area the square holds (convective
    /// quasi-equilibrium, Arakawa and Schubert 1974). The square's n-th seed draws from n to n + 1.
    /// </param>
    /// <returns>The cell, if one grows, and how many a square holding food like the seed's hosts in a slot.</returns>
    public (ConvectiveCell? Cell, double Hosts) Live(double x, double z, double bornHours, double renewal)
    {
        var food = convection.At(x, z, bornHours);
        if (food.StormsPerHour <= 0) return (null, 0);
        var cell = Cell(food, x, z, bornHours);
        var hosts = food.StormsPerHour * config.SlotHours * SeedArea / cell.FuelArea;
        return (renewal < hosts && cell.EndHours - bornHours <= config.LongestLifeHours ? cell : null, hosts);
    }

    private double SeedArea => config.SeedKm * config.SeedKm * SquareMetresPerSquareKm;

    public ConvectiveCell Cell(Food food, double x, double z, double hours)
    {
        var sounding = food.Sounding;
        var depth = sounding.ElMetres - sounding.LclMetres;
        var radius = depth / config.AspectRatio / 2;
        var updraft = config.UpdraftShare * Math.Sqrt(2 * sounding.Cape);
        var risen = hours + ClimbOverTopSpeed * depth / updraft / SecondsPerHour;
        var falls = (sounding.LclMetres + sounding.ElMetres) / 2 / config.DropMps / SecondsPerHour;
        var rain = risen + falls;

        var cloudPascals = sounding.LclPascals - sounding.ElPascals;
        var layerPascals = sounding.SurfacePascals - convection.Column.Pascals(sounding.SurfacePascals, food.ColumnCelsius, air.BoundaryLayerMetres);
        var fuel = radius * Math.Sqrt(cloudPascals / layerPascals);

        var kelvin = Moisture.Kelvin + food.AirCelsius;
        var cold = food.AirCelsius - sounding.WetBulbCelsius;
        var downburst = config.DowndraftShare * Math.Sqrt(2 * sounding.Dcape);
        var gust = Math.Cbrt(config.GustFront.SpeedConstant * radius * radius * downburst * Moisture.Gravity * cold / kelvin);
        var cut = rain + (gust > 0 ? ConvectiveCell.SpreadHours(radius, fuel, gust) : falls);
        var end = cut + falls;

        var rained = config.PrecipitationEfficiency * food.CondensedHumidity * cloudPascals / (WaterDensity * Moisture.Gravity) * MillimetresPerMetre;
        var flashes = sounding.TopCelsius < 0
            ? config.Lightning.PerMinute(sounding.ElMetres / MetresPerKm, food.SeaShare)
              * config.Lightning.GroundShare((sounding.ElMetres - sounding.FreezingMetres) / MetresPerKm)
            : 0;

        return new ConvectiveCell(x, z, hours, globe.Blocks(food.SteerX * SecondsPerHour), globe.Blocks(food.SteerZ * SecondsPerHour), radius, fuel,
            rain, cut, end, rained / (cut - rain + (end - cut) / 2), gust, cold, flashes, sounding.ElMetres);
    }
}
