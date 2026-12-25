using System;
using System.Collections.Concurrent;

namespace RoughSeas.Climate;

/// <param name="Celsius">The worldgen yearly mean at sea level.</param>
/// <param name="Wetness">The worldgen rainfall, 0 to 1.</param>
/// <param name="Maritime">The share of the sea's air, 0 inland to 1 on the open ocean.</param>
public readonly record struct ClimateCell(int X, int Z, double Latitude, double Celsius, double Wetness, double SeaShare, double GroundMetres, double Maritime);

public class StaticMap
{
    private readonly int cellBlocks;
    private readonly WorldClimate climate;
    private readonly LandformHeights ground;
    private readonly Func<double, double> latitude;
    private readonly SeaShares sea;
    private readonly MaritimeField maritime;
    private readonly ConcurrentDictionary<(int X, int Z), ClimateCell> cells = new(Environment.ProcessorCount, 0);

    public StaticMap(StaticMapConfig config, WorldClimate climate, SeaShares sea, LandformHeights ground, Func<double, double> latitude, double blockMetres,
        Action<string, object[]>? log = null)
    {
        cellBlocks = config.CellBlocks;
        this.climate = climate;
        this.ground = ground;
        this.latitude = latitude;
        this.sea = sea;
        maritime = new MaritimeField((x, z) => sea.At(x * cellBlocks, z * cellBlocks), config, cellBlocks * blockMetres / 1000, log);
    }

    public int CellBlocks => cellBlocks;

    public WorldClimate Climate => climate;

    public double Latitude(double z) => latitude(z);

    public (int X, int Z) CellOf(double x, double z) => ((int)Math.Floor(x / cellBlocks), (int)Math.Floor(z / cellBlocks));

    public ClimateCell CellAt(double x, double z)
    {
        var (cellX, cellZ) = CellOf(x, z);
        return Cell(cellX, cellZ);
    }

    public ClimateCell Cell(int cellX, int cellZ) => cells.GetOrAdd((cellX, cellZ), static (key, map) => map.Build(key.X, key.Z), this);

    public double MaritimeAt(double x, double z)
    {
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        var (east, south) = (cellX - westX, cellZ - northZ);
        var north = maritime.At(westX, northZ) * (1 - east) + maritime.At(westX + 1, northZ) * east;
        var southern = maritime.At(westX, northZ + 1) * (1 - east) + maritime.At(westX + 1, northZ + 1) * east;
        return north * (1 - south) + southern * south;
    }

    public double Maritime(int cellX, int cellZ) => maritime.At(cellX, cellZ);

    public void Warm(double x, double z, int blocks) => maritime.Warm(x / cellBlocks, z / cellBlocks, (double)blocks / cellBlocks);

    public void Forget()
    {
        maritime.Forget();
        cells.Clear();
    }

    private ClimateCell Build(int cellX, int cellZ)
    {
        var (x, z) = ((cellX + 0.5) * cellBlocks, (cellZ + 0.5) * cellBlocks);
        var (celsius, rainfall) = climate.At(x, z);
        return new ClimateCell(cellX, cellZ, latitude(z), celsius, rainfall, sea.Of(cellX * cellBlocks, cellZ * cellBlocks, cellBlocks),
            ground.MetresAboveSea(cellX * cellBlocks, cellZ * cellBlocks, cellBlocks), maritime.At(cellX, cellZ));
    }
}
