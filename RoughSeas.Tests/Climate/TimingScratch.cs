using System.Diagnostics;
using RoughSeas.Climate;
using RoughSeas.Tests.SeaAndWeather;
using Xunit.Abstractions;
namespace RoughSeas.Tests.Climate;
public class TimingScratch(ITestOutputHelper output)
{
    [Fact]
    public void Time()
    {
        var ocean = Fixtures.Ocean(7, "0.6");
        var sw = Stopwatch.StartNew();
        var shares = new SeaShares(ocean, new OceanCalibration(Fixtures.ClimateConfig().Ocean));
        var one = shares.Of(500000, 500000, 512);
        output.WriteLine($"one share {sw.Elapsed.TotalMilliseconds} ms");
        sw.Restart();
        for (var i = 0; i < 200; i++) shares.Of(500000 + i * 512, 600000, 512);
        output.WriteLine($"200 shares {sw.Elapsed.TotalMilliseconds} ms");
        var field = new MaritimeField((x, z) => shares.At(x * 512, z * 512), Fixtures.ClimateConfig().Map, 102.4);
        sw.Restart();
        var w = field.At(1000, 1000);
        output.WriteLine($"first maritime {w:0.00} {sw.Elapsed.TotalMilliseconds} ms");
        sw.Restart();
        for (var i = 1; i < 20; i++) field.At(1000 + i, 1000);
        output.WriteLine($"19 neighbours {sw.Elapsed.TotalMilliseconds} ms");
    }
}
