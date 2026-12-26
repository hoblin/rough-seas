using System;

namespace RoughSeas.Climate;

/// <summary>A cell's value laid bilinearly between the cells' middles, the same on the server and on a client.</summary>
public static class CellBlend
{
    public static double? At(double x, double z, int cellBlocks, Func<int, int, double?> cell)
    {
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        var (east, south) = (cellX - westX, cellZ - northZ);
        if (Row(westX, northZ, east, cell) is not { } north) return null;
        if (south == 0) return north;
        if (Row(westX, northZ + 1, east, cell) is not { } southern) return null;
        return north * (1 - south) + southern * south;
    }

    private static double? Row(int westX, int z, double east, Func<int, int, double?> cell)
    {
        if (cell(westX, z) is not { } west) return null;
        if (east == 0) return west;
        if (cell(westX + 1, z) is not { } eastern) return null;
        return west * (1 - east) + eastern * east;
    }
}
