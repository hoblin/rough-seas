using System;
using System.Collections.Concurrent;
using RoughSeas.Climate;

namespace RoughSeas.SeaAndWeather;

public class ThermalPressure(ThermalConfig config, StaticMap map, Seasons seasons, Globe globe, Func<float?> seasonOverride)
{
    private const double Gravity = 9.81;
    private const double GasConstant = 287.05;
    private const double Kelvin = 273.15;

    private readonly ConcurrentDictionary<(int X, int Z), (double Celsius, double SeaShare)> nodes = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z), double> smoothed = new(Environment.ProcessorCount, 0);

    public double Pascals(double x, double z, double yearRel)
    {
        var land = NodeGrid.At(x, z, config.NodeBlocks, Smoothed);
        if (land <= 0) return 0;
        var latitude = globe.Latitude(z);
        var contrast = seasons.Land(latitude, yearRel, seasonOverride()) - seasons.Sea(latitude, yearRel, seasonOverride());
        var kelvin = Kelvin + NodeGrid.At(x, z, config.NodeBlocks, Celsius);
        return -config.SurfacePascals * Gravity * config.DepthMetres / (GasConstant * kelvin) * land * contrast / kelvin;
    }

    public void Forget()
    {
        nodes.Clear();
        smoothed.Clear();
    }

    private double Smoothed(int nodeX, int nodeZ) => smoothed.GetOrAdd((nodeX, nodeZ), static (node, field) => field.Smooth(node.X, node.Z), this);

    private double Smooth(int nodeX, int nodeZ)
    {
        var sigma = globe.Blocks(config.SmoothingKm * 1000) / config.NodeBlocks;
        var reach = (int)Math.Ceiling(2 * sigma);
        double weighed = 0, weights = 0;
        for (var dz = -reach; dz <= reach; dz++)
        for (var dx = -reach; dx <= reach; dx++)
        {
            var weight = Math.Exp(-(dx * dx + dz * dz) / (2 * sigma * sigma));
            weighed += weight * LandShare(nodeX + dx, nodeZ + dz);
            weights += weight;
        }
        return weighed / weights;
    }

    private double LandShare(int nodeX, int nodeZ) => 1 - Node(nodeX, nodeZ).SeaShare;

    private double Celsius(int nodeX, int nodeZ) => Node(nodeX, nodeZ).Celsius;

    private (double Celsius, double SeaShare) Node(int nodeX, int nodeZ) => nodes.GetOrAdd((nodeX, nodeZ), static (node, field) => field.CellUnder(node.X, node.Z), this);

    private (double Celsius, double SeaShare) CellUnder(int nodeX, int nodeZ)
    {
        var cellX = (int)Math.Floor((nodeX + 0.5) * config.NodeBlocks / map.CellBlocks);
        var cellZ = (int)Math.Floor((nodeZ + 0.5) * config.NodeBlocks / map.CellBlocks);
        return map.CelsiusAndSeaShare(cellX, cellZ);
    }
}
