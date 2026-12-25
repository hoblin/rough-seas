using System;
using System.Collections.Concurrent;

namespace RoughSeas.Climate;

/// <param name="Celsius">The worldgen yearly mean at sea level.</param>
/// <param name="Wetness">The worldgen rainfall, 0 to 1.</param>
public readonly record struct ClimateCell(int X, int Z, double Latitude, double Celsius, double Wetness, double SeaShare, double GroundBlocks);

/// <summary>
/// The climate's cells, fixed on the world and each worked out when first asked, from the world's own layers alone, so a
/// place answers the same before and after it is built. A cell is kept with the ocean calibration it was read by.
/// </summary>
public class StaticMap(StaticMapConfig config, WorldClimate climate, SeaShares sea, LandformHeights ground, Func<double, double> latitude,
    Func<int> calibration, Action<string, object[]>? log = null)
{
    private readonly SeaShares sea = sea;
    private readonly ConcurrentDictionary<(int X, int Z, int Calibration), ClimateCell> cells = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, int Calibration), double> shares = new(Environment.ProcessorCount, 0);

    public int CellBlocks => config.CellBlocks;

    public (int X, int Z) CellOf(double x, double z) => ((int)Math.Floor(x / CellBlocks), (int)Math.Floor(z / CellBlocks));

    public ClimateCell CellAt(double x, double z)
    {
        var (cellX, cellZ) = CellOf(x, z);
        return Cell(cellX, cellZ);
    }

    public ClimateCell Cell(int cellX, int cellZ) => cells.GetOrAdd((cellX, cellZ, calibration()), static (key, map) => map.Build(key.X, key.Z), this);

    public double SeaShare(int cellX, int cellZ) =>
        shares.GetOrAdd((cellX, cellZ, calibration()), static (key, map) => map.sea.Of(key.X * map.CellBlocks, key.Z * map.CellBlocks, map.CellBlocks), this);

    public double SeaShareAt(double x, double z)
    {
        var (cellX, cellZ) = (x / CellBlocks - 0.5, z / CellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        var (east, south) = (cellX - westX, cellZ - northZ);
        var north = SeaShare(westX, northZ) * (1 - east) + SeaShare(westX + 1, northZ) * east;
        var southern = SeaShare(westX, northZ + 1) * (1 - east) + SeaShare(westX + 1, northZ + 1) * east;
        return north * (1 - south) + southern * south;
    }

    public void Forget()
    {
        cells.Clear();
        shares.Clear();
    }

    private ClimateCell Build(int cellX, int cellZ)
    {
        var (x, z) = ((cellX + 0.5) * CellBlocks, (cellZ + 0.5) * CellBlocks);
        var (celsius, rainfall) = climate.At(x, z);
        var cell = new ClimateCell(cellX, cellZ, latitude(z), celsius, rainfall, SeaShare(cellX, cellZ),
            ground.BlocksAboveSea(cellX * CellBlocks, cellZ * CellBlocks, CellBlocks));
        log?.Invoke("cell {0} {1}: latitude {2:0.0}°, {3:0.0} °C, wetness {4:0.00}, sea {5:0.00}, ground {6:0} blocks above the sea",
            [cellX, cellZ, cell.Latitude * 90, celsius, rainfall, cell.SeaShare, cell.GroundBlocks]);
        return cell;
    }
}
