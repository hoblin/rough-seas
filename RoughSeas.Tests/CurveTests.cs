namespace RoughSeas.Tests;

public class CurveTests
{
    [Fact]
    public void ReadsBetweenItsPointsInAStraightLine()
    {
        double[][] curve = [[0, 0], [2, 1], [4, 0]];
        Assert.Equal(0.5, Curve.At(curve, 1), 6);
        Assert.Equal(0.25, Curve.At(curve, 3.5), 6);
    }

    [Fact]
    public void HoldsItsEndsBeyondItsPoints()
    {
        double[][] curve = [[1, 0.2], [3, 0.8]];
        Assert.Equal(0.2, Curve.At(curve, -5));
        Assert.Equal(0.8, Curve.At(curve, 10));
    }

    [Fact]
    public void IsNothingWithoutPoints() => Assert.Equal(0, Curve.At([], 1));
}
