using System;
using System.Collections.Concurrent;
using RoughSeas.Climate;

namespace RoughSeas.SeaAndWeather;

public readonly record struct Around(double GradientX, double GradientZ, double Celsius, double SeaShare, double SeaCelsius)
{
    public double GradientCelsiusPerMetre => Math.Sqrt(GradientX * GradientX + GradientZ * GradientZ);
}

public interface ISurroundings
{
    Around At(double x, double z, double hours);

    void Forget();
}

public class Surroundings(LowsConfig config, StaticMap map, Seasons seasons, Globe globe, double hoursPerDay, double freezingCelsius,
    Func<double, double, double, double> seasonalCelsius, Func<float?> seasonOverride, Func<double, double> yearRel) : ISurroundings
{
    private const int CacheLimit = 65536;

    private readonly ConcurrentDictionary<(int X, int Z), (double Celsius, double SeaShare)> cells = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Day), double> temperatures = new(Environment.ProcessorCount, 0);
    private Lattice? lattice;

    public Around At(double x, double z, double hours)
    {
        var values = System.Threading.LazyInitializer.EnsureInitialized(ref lattice, () => new Lattice(config.NodeBlocks, hoursPerDay, false, (atX, atZ, atHours) =>
        {
            var read = Read(atX, atZ, atHours);
            return [read.GradientX, read.GradientZ, read.Celsius, read.SeaShare, read.SeaCelsius];
        })).At(x, z, hours);
        return new Around(values[0], values[1], values[2], values[3], values[4]);
    }

    private Around Read(double x, double z, double hours)
    {
        var day = (long)Math.Floor(hours / hoursPerDay);
        var span = globe.Blocks(config.GradientSpanKm * 1000);
        var east = Temperature(x + span, z, day) - Temperature(x - span, z, day);
        var south = Temperature(x, z + span, day) - Temperature(x, z - span, day);
        var across = globe.Metres(2 * span);
        var cell = Node(x, z);
        var (latitude, season) = (globe.Latitude(z), yearRel(hours));
        var sea = Math.Max(freezingCelsius, cell.Celsius + seasons.Sea(latitude, season, seasonOverride()));
        return new Around(east / across, south / across, Temperature(x, z, day), cell.SeaShare, sea);
    }

    public void Forget()
    {
        cells.Clear();
        temperatures.Clear();
        lattice?.Forget();
    }

    private double Temperature(double x, double z, long day)
    {
        var nodes = config.NodeBlocks;
        var (gridX, gridZ) = (x / nodes - 0.5, z / nodes - 0.5);
        var (westX, northZ) = ((int)Math.Floor(gridX), (int)Math.Floor(gridZ));
        var (eastShare, southShare) = (gridX - westX, gridZ - northZ);
        var north = NodeTemperature(westX, northZ, day) * (1 - eastShare) + NodeTemperature(westX + 1, northZ, day) * eastShare;
        var south = NodeTemperature(westX, northZ + 1, day) * (1 - eastShare) + NodeTemperature(westX + 1, northZ + 1, day) * eastShare;
        return north * (1 - southShare) + south * southShare;
    }

    private double NodeTemperature(int nodeX, int nodeZ, long day)
    {
        if (temperatures.TryGetValue((nodeX, nodeZ, day), out var celsius)) return celsius;
        if (temperatures.Count > CacheLimit) temperatures.Clear();
        return temperatures.GetOrAdd((nodeX, nodeZ, day), static (key, around) => around.ReadTemperature(key.X, key.Z, key.Day), this);
    }

    private double ReadTemperature(int nodeX, int nodeZ, long day)
    {
        var (x, z) = Middle(nodeX, nodeZ);
        return seasonalCelsius(x, z, day * hoursPerDay);
    }

    private (double Celsius, double SeaShare) Node(double x, double z)
    {
        var key = ((int)Math.Floor(x / config.NodeBlocks), (int)Math.Floor(z / config.NodeBlocks));
        return cells.GetOrAdd(key, static (node, around) => around.ReadCell(node.X, node.Z), this);
    }

    private (double Celsius, double SeaShare) ReadCell(int nodeX, int nodeZ)
    {
        var (x, z) = Middle(nodeX, nodeZ);
        var (cellX, cellZ) = map.CellOf(x, z);
        return map.CelsiusAndSeaShare(cellX, cellZ);
    }

    private (double X, double Z) Middle(int nodeX, int nodeZ)
    {
        var cellsPerNode = config.NodeBlocks / map.CellBlocks;
        return ((nodeX * cellsPerNode + cellsPerNode / 2 + 0.5) * map.CellBlocks, (nodeZ * cellsPerNode + cellsPerNode / 2 + 0.5) * map.CellBlocks);
    }
}
