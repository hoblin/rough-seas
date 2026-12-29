using System;
using RoughSeas.Climate;

namespace RoughSeas.SeaAndWeather;

/// <param name="currentKelvin">How much warmer than its climate's a current makes the water.</param>
public class ClimateSurface(ClimateMap map, Func<double, double> latitude, double hoursPerDay, double freezingCelsius, Func<double, double, double> currentKelvin) : IAirSurface
{
    public Surface At(double x, double z, double hours)
    {
        var cell = map.Static.CellAt(x, z);
        var (lat, yearRel) = (latitude(z), map.YearRel(hours / hoursPerDay));
        var land = map.LandCelsius(cell.Celsius, lat, yearRel);
        var water = Math.Max(freezingCelsius, map.WaterCelsius(cell.Celsius, lat, yearRel) + (cell.SeaShare > 0 ? currentKelvin(x, z) : 0));
        return new Surface(land, water, cell.Wetness, cell.SeaShare);
    }

    public double UsualCelsius(double x, double z, double hours)
    {
        var cell = map.Static.CellAt(x, z);
        return map.AirCelsius(cell.Celsius, latitude(z), map.YearRel(hours / hoursPerDay), cell.SeaShare);
    }
}

public class CoarseSurface(IAirSurface fine, int nodeBlocks, double hoursPerDay) : IAirSurface
{
    private readonly Lattice lattice = new(nodeBlocks, hoursPerDay, false, (x, z, hours) =>
    {
        var under = fine.At(x, z, hours);
        return [under.LandCelsius, under.WaterCelsius, under.Wetness, under.SeaShare, fine.UsualCelsius(x, z, hours)];
    });

    public Surface At(double x, double z, double hours)
    {
        var values = lattice.At(x, z, hours);
        return new Surface(values[0], values[1], values[2], values[3]);
    }

    public double UsualCelsius(double x, double z, double hours) => lattice.At(x, z, hours)[4];

    public void Forget() => lattice.Forget();
}
