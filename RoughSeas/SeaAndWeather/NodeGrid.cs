using System;

namespace RoughSeas.SeaAndWeather;

public static class NodeGrid
{
    public static double At(double x, double z, int nodeBlocks, Func<int, int, double> node)
    {
        var (gridX, gridZ) = (x / nodeBlocks - 0.5, z / nodeBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(gridX), (int)Math.Floor(gridZ));
        var (east, south) = (gridX - westX, gridZ - northZ);
        Span<double> rows = stackalloc double[4];
        for (var row = 0; row < 4; row++)
        {
            var nodeZ = northZ - 1 + row;
            rows[row] = CatmullRom(node(westX - 1, nodeZ), node(westX, nodeZ), node(westX + 1, nodeZ), node(westX + 2, nodeZ), east);
        }
        return CatmullRom(rows[0], rows[1], rows[2], rows[3], south);
    }

    public static double CatmullRom(double before, double from, double to, double after, double t) =>
        from + 0.5 * t * (to - before + t * (2 * before - 5 * from + 4 * to - after + t * (3 * (from - to) + after - before)));
}
