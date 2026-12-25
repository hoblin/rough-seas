namespace RoughSeas;

/// <summary>A quantity given in a config as points of (x, y), linear between them and level beyond the first and the last.</summary>
public static class Curve
{
    public static double At(double[][] points, double x)
    {
        if (points.Length == 0) return 0;
        if (x <= points[0][0]) return points[0][1];

        for (var i = 1; i < points.Length; i++)
        {
            var (from, to) = (points[i - 1], points[i]);
            if (x <= to[0]) return from[1] + (to[1] - from[1]) * (x - from[0]) / (to[0] - from[0]);
        }
        return points[^1][1];
    }
}
