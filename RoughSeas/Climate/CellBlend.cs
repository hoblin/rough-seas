using System;

namespace RoughSeas.Climate;

/// <summary>A cell's value laid bilinearly between the cells' middles, the same on the server and on a client.</summary>
public static class CellBlend
{
    public static double? At(double x, double z, int cellBlocks, Func<int, int, double?> cell)
    {
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        if (cell(westX, northZ) is not { } northWest || cell(westX + 1, northZ) is not { } northEast
            || cell(westX, northZ + 1) is not { } southWest || cell(westX + 1, northZ + 1) is not { } southEast) return null;
        var (east, south) = (cellX - westX, cellZ - northZ);
        return (northWest * (1 - east) + northEast * east) * (1 - south) + (southWest * (1 - east) + southEast * east) * south;
    }
}
