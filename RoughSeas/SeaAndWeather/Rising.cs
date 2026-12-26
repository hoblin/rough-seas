using System;
using RoughSeas.Climate;

namespace RoughSeas.SeaAndWeather;

public class Rising(AirConfig config, StaticMap map, Globe globe, Func<double, double, double, (double X, double Z)> boundaryLayerWind)
{
    public double MetresPerSecond(double x, double z, double hours) => Converging(x, z, hours) + Lifted(x, z, hours);

    public double Converging(double x, double z, double hours)
    {
        var step = config.DivergenceStepBlocks;
        var (eastX, _) = boundaryLayerWind(x + step, z, hours);
        var (westX, _) = boundaryLayerWind(x - step, z, hours);
        var (_, southZ) = boundaryLayerWind(x, z + step, hours);
        var (_, northZ) = boundaryLayerWind(x, z - step, hours);
        var divergence = (eastX - westX + southZ - northZ) / globe.Metres(2 * step);
        return -config.BoundaryLayerMetres * divergence;
    }

    public double Lifted(double x, double z, double hours)
    {
        var step = map.CellBlocks / 2.0;
        var slopeX = (Ground(x + step, z) - Ground(x - step, z)) / globe.Metres(2 * step);
        var slopeZ = (Ground(x, z + step) - Ground(x, z - step)) / globe.Metres(2 * step);
        var (windX, windZ) = boundaryLayerWind(x, z, hours);
        return windX * slopeX + windZ * slopeZ;
    }

    private double Ground(double x, double z) => CellBlend.At(x, z, map.CellBlocks, (cellX, cellZ) => map.Cell(cellX, cellZ).GroundBlocks)!.Value;
}
