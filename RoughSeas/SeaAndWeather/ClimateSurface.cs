using System;
using RoughSeas.Climate;

namespace RoughSeas.SeaAndWeather;

public class ClimateSurface(ClimateMap map, Func<double, double> latitude, double hoursPerDay, double freezingCelsius) : IAirSurface
{
    public Surface At(double x, double z, double hours)
    {
        var cell = map.Static.CellAt(x, z);
        var (lat, yearRel, seasonOverride) = (latitude(z), map.YearRel(hours / hoursPerDay), map.SeasonOverride);
        var land = cell.Celsius + map.Seasons.Land(lat, yearRel, seasonOverride);
        var water = Math.Max(freezingCelsius, cell.Celsius + map.Seasons.Sea(lat, yearRel, seasonOverride));
        return new Surface(cell.SeaShare * water + (1 - cell.SeaShare) * land, cell.Wetness, cell.SeaShare);
    }

    public double UsualCelsius(double x, double z, double hours)
    {
        var cell = map.Static.CellAt(x, z);
        return cell.Celsius + map.Seasons.Air(latitude(z), map.YearRel(hours / hoursPerDay), map.SeasonOverride, cell.SeaShare);
    }
}

public class CoarseSurface(IAirSurface fine, int nodeBlocks, double hoursPerDay) : IAirSurface
{
    private readonly Lattice lattice = new(nodeBlocks, hoursPerDay, false, (x, z, hours) =>
    {
        var under = fine.At(x, z, hours);
        return [under.Celsius, under.Wetness, under.SeaShare, fine.UsualCelsius(x, z, hours)];
    });

    public Surface At(double x, double z, double hours)
    {
        var values = lattice.At(x, z, hours);
        return new Surface(values[0], values[1], values[2]);
    }

    public double UsualCelsius(double x, double z, double hours) => lattice.At(x, z, hours)[3];

    public void Forget() => lattice.Forget();
}
