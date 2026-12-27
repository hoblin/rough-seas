using System;
using System.Collections.Concurrent;

namespace RoughSeas.SeaAndWeather;

public readonly record struct CoarseAir(double WindX, double WindZ, double Rising);

public class CoarseField(int nodeBlocks, double stepHours, Func<double, double, double, CoarseAir> read)
{
    private const int CacheLimit = 262144;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), CoarseAir> nodes = new(Environment.ProcessorCount, 0);

    public CoarseAir At(double x, double z, double hours)
    {
        var at = hours / stepHours;
        var slot = (long)Math.Floor(at);
        var later = at - slot;
        var (gridX, gridZ) = (x / nodeBlocks - 0.5, z / nodeBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(gridX), (int)Math.Floor(gridZ));
        var (east, south) = (gridX - westX, gridZ - northZ);
        double windX = 0, windZ = 0, rising = 0;
        for (var dt = 0; dt <= 1; dt++)
        for (var dz = 0; dz <= 1; dz++)
        for (var dx = 0; dx <= 1; dx++)
        {
            var weight = (dt == 0 ? 1 - later : later) * (dz == 0 ? 1 - south : south) * (dx == 0 ? 1 - east : east);
            if (weight == 0) continue;
            var node = Node(westX + dx, northZ + dz, slot + dt);
            windX += weight * node.WindX;
            windZ += weight * node.WindZ;
            rising += weight * node.Rising;
        }
        return new CoarseAir(windX, windZ, rising);
    }

    public void Forget() => nodes.Clear();

    private CoarseAir Node(int nodeX, int nodeZ, long slot)
    {
        if (nodes.TryGetValue((nodeX, nodeZ, slot), out var node)) return node;
        if (nodes.Count > CacheLimit) nodes.Clear();
        return nodes.GetOrAdd((nodeX, nodeZ, slot), static (key, field) => field.Read(key.X, key.Z, key.Slot), this);
    }

    private CoarseAir Read(int nodeX, int nodeZ, long slot) => read((nodeX + 0.5) * nodeBlocks, (nodeZ + 0.5) * nodeBlocks, slot * stepHours);
}
