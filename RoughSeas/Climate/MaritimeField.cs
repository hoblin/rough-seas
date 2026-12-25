using System;
using System.Collections.Concurrent;

namespace RoughSeas.Climate;

public class MaritimeField(Func<int, int, double> seaShare, StaticMapConfig config, double cellKm)
{
    private readonly Func<int, int, double> seaShare = seaShare;
    private readonly ConcurrentDictionary<(int X, int Z), double> shares = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z), double> farShares = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z), double> maritime = new(Environment.ProcessorCount, 0);

    private double ReachKm => config.MaritimeReachKm;
    private double LimitKm => config.KernelReaches * config.MaritimeReachKm;

    public double Share(int cellX, int cellZ) => shares.GetOrAdd((cellX, cellZ), static (key, field) => field.seaShare(key.X, key.Z), this);

    public double At(int cellX, int cellZ) => maritime.GetOrAdd((cellX, cellZ), static (key, field) => field.Sum(key.X, key.Z), this);

    public void Forget()
    {
        shares.Clear();
        farShares.Clear();
        maritime.Clear();
    }

    private double Sum(int cellX, int cellZ)
    {
        var far = config.FarCells;
        var (farX, farZ) = ((int)Math.Floor((double)cellX / far), (int)Math.Floor((double)cellZ / far));
        var reach = (int)Math.Ceiling(LimitKm / (far * cellKm)) + 1;
        double sea = 0, weight = 0;
        for (var blockZ = farZ - reach; blockZ <= farZ + reach; blockZ++)
        for (var blockX = farX - reach; blockX <= farX + reach; blockX++)
        {
            if (Math.Abs(blockX - farX) <= 1 && Math.Abs(blockZ - farZ) <= 1)
            {
                for (var z = blockZ * far; z < (blockZ + 1) * far; z++)
                for (var x = blockX * far; x < (blockX + 1) * far; x++)
                {
                    Add(Weight(x - cellX, z - cellZ), Share(x, z));
                }
                continue;
            }
            var block = Weight(blockX * far + far / 2.0 - 0.5 - cellX, blockZ * far + far / 2.0 - 0.5 - cellZ);
            if (block > 0) Add(block * far * far, FarShare(blockX, blockZ));
        }
        return sea / weight;

        void Add(double kernel, double share)
        {
            sea += kernel * share;
            weight += kernel;
        }
    }

    private double Weight(double cellsX, double cellsZ)
    {
        var km = Math.Sqrt(cellsX * cellsX + cellsZ * cellsZ) * cellKm;
        return km > LimitKm ? 0 : Math.Exp(-km / ReachKm);
    }

    private double FarShare(int blockX, int blockZ) => farShares.GetOrAdd((blockX, blockZ), static (key, field) => field.Sample(key.X, key.Z), this);

    private double Sample(int blockX, int blockZ)
    {
        var (far, samples) = (config.FarCells, config.FarSamplesPerSide);
        var total = 0.0;
        for (var j = 0; j < samples; j++)
        for (var i = 0; i < samples; i++)
        {
            total += Share(blockX * far + (2 * i + 1) * far / (2 * samples), blockZ * far + (2 * j + 1) * far / (2 * samples));
        }
        return total / (samples * samples);
    }
}
