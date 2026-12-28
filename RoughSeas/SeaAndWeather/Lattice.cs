using System;
using System.Collections.Concurrent;

namespace RoughSeas.SeaAndWeather;

public class Lattice(int nodeBlocks, double slotHours, bool acrossTime, Func<double, double, double, double[]> read)
{
    private const int CacheLimit = 262144;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), double[]> nodes = new(Environment.ProcessorCount, 0);
    private int added;

    public double[] At(double x, double z, double hours)
    {
        var at = hours / slotHours;
        var slot = (long)Math.Floor(at);
        var later = acrossTime ? at - slot : 0;
        var (gridX, gridZ) = (x / nodeBlocks - 0.5, z / nodeBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(gridX), (int)Math.Floor(gridZ));
        var (east, south) = (gridX - westX, gridZ - northZ);
        double[]? blended = null;
        for (var dt = 0; dt <= 1; dt++)
        for (var dz = 0; dz <= 1; dz++)
        for (var dx = 0; dx <= 1; dx++)
        {
            var weight = (dt == 0 ? 1 - later : later) * (dz == 0 ? 1 - south : south) * (dx == 0 ? 1 - east : east);
            if (weight == 0) continue;
            var node = Node(westX + dx, northZ + dz, slot + dt);
            blended ??= new double[node.Length];
            for (var i = 0; i < node.Length; i++) blended[i] += weight * node[i];
        }
        return blended!;
    }

    public void Forget()
    {
        added = 0;
        nodes.Clear();
    }

    private double[] Node(int nodeX, int nodeZ, long slot)
    {
        if (nodes.TryGetValue((nodeX, nodeZ, slot), out var node)) return node;
        if (System.Threading.Interlocked.Increment(ref added) > CacheLimit)
        {
            added = 0;
            nodes.Clear();
        }
        return nodes.GetOrAdd((nodeX, nodeZ, slot), static (key, lattice) => lattice.Read(key.X, key.Z, key.Slot), this);
    }

    private double[] Read(int nodeX, int nodeZ, long slot) => read((nodeX + 0.5) * nodeBlocks, (nodeZ + 0.5) * nodeBlocks, slot * slotHours);
}
