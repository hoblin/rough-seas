using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using Vintagestory.API.MathTools;

namespace RoughSeas.Climate;

/// <summary>
/// The share of the sea's air at a place: the world's sea weighed by e^(−d/reach), summed at the points of a grid fixed on
/// the world and laid bilinearly between them, so a place's answer has no seams and doesn't depend on what was asked before.
/// </summary>
public class MaritimeField(Func<double, double, double> seaAt, StaticMapConfig config, double cellKm, Action<string, object[]>? log = null)
{
    private readonly Func<double, double, double> seaAt = seaAt;
    private readonly ConcurrentDictionary<(int X, int Z), double> samples = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z), double> nodes = new(Environment.ProcessorCount, 0);

    private double ReachCells => config.MaritimeReachKm / cellKm;
    private double StepCells => ReachCells / config.SamplesPerReach;

    public double At(int cellX, int cellZ)
    {
        var step = StepCells;
        var (nodeX, nodeZ) = ((cellX + 0.5) / step - 0.5, (cellZ + 0.5) / step - 0.5);
        var (westX, northZ) = ((int)Math.Floor(nodeX), (int)Math.Floor(nodeZ));
        var (east, south) = (nodeX - westX, nodeZ - northZ);
        var north = Node(westX, northZ) * (1 - east) + Node(westX + 1, northZ) * east;
        var southern = Node(westX, northZ + 1) * (1 - east) + Node(westX + 1, northZ + 1) * east;
        return north * (1 - south) + southern * south;
    }

    public void Warm(double cellX, double cellZ, double radiusCells)
    {
        var step = StepCells;
        var (fromX, toX) = ((int)Math.Floor((cellX - radiusCells) / step), (int)Math.Ceiling((cellX + radiusCells) / step));
        var (fromZ, toZ) = ((int)Math.Floor((cellZ - radiusCells) / step), (int)Math.Ceiling((cellZ + radiusCells) / step));
        for (var z = fromZ; z <= toZ; z++)
        for (var x = fromX; x <= toX; x++)
        {
            Node(x, z);
        }
    }

    public void Forget()
    {
        samples.Clear();
        nodes.Clear();
    }

    private double Node(int nodeX, int nodeZ) => nodes.GetOrAdd((nodeX, nodeZ), static (key, field) => field.Sum(key.X, key.Z), this);

    private double Sum(int nodeX, int nodeZ)
    {
        var started = Stopwatch.GetTimestamp();
        var (step, reach) = (StepCells, ReachCells);
        var (limit, taper) = (config.KernelReaches * reach, config.TaperReaches * reach);
        var (centreX, centreZ) = ((nodeX + 0.5) * step, (nodeZ + 0.5) * step);
        double sea = 0, weight = 0;
        var span = (int)Math.Ceiling(limit / step);
        for (var z = nodeZ - span; z <= nodeZ + span; z++)
        for (var x = nodeX - span; x <= nodeX + span; x++)
        {
            var cells = Math.Sqrt((x - nodeX) * (x - nodeX) + (z - nodeZ) * (z - nodeZ)) * step;
            if (cells >= limit) continue;
            var kernel = Math.Exp(-cells / reach) * (1 - GameMath.Smootherstep(Math.Clamp((cells - limit + taper) / taper, 0, 1)));
            sea += kernel * Sample(x, z, step);
            weight += kernel;
        }
        log?.Invoke("node {0} {1}, cell {2:0} {3:0}: the sea's air {4:0.000} in {5:0.0} ms", [nodeX, nodeZ, centreX, centreZ, sea / weight, Stopwatch.GetElapsedTime(started).TotalMilliseconds]);
        return sea / weight;
    }

    private double Sample(int x, int z, double step) =>
        samples.GetOrAdd((x, z), static (key, state) => state.Field.seaAt((key.X + 0.5) * state.Step, (key.Z + 0.5) * state.Step), (Field: this, Step: step));
}
