using RoughSeas.Climate;
using Vintagestory.API.Datastructures;

namespace RoughSeas.Tests.Climate;

public class ClimateMapTests
{
    private const long Seed = 1234;
    private const double DaysPerYear = 108;
    private const double X = 512000;
    private const double Z = 928000;

    private class OpenOcean : IOceanMap
    {
        public int At(int pixelX, int pixelZ) => 255;
    }

    private static ClimateMap Map()
    {
        var climate = ClimateFixtures.Climate(Seed);
        var ocean = new OpenOcean();
        var calibration = new OceanCalibration(ClimateFixtures.Config().Ocean);
        var flat = new RegionMaps((_, _) => new IntDataMap2D { Data = new int[40 * 40], Size = 40, TopLeftPadding = 4, BottomRightPadding = 4 },
            () => null, 32, 4);
        var cells = new StaticMap(ClimateFixtures.Config().Map, climate, new SeaShares(ocean, calibration), new LandformHeights(flat, () => null, ocean, 110, 256),
            _ => 0.5, () => calibration.SeaFrom);
        return new ClimateMap(cells, new Seasons(ClimateFixtures.Config().Seasons), climate, _ => 0.5, () => DaysPerYear, () => null);
    }

    private static readonly double[] Year = Enumerable.Range(0, 1080).Select(tenth => tenth / 10.0).ToArray();

    [Fact]
    public void CoolsHighGroundNoFurtherThanVanillasColdestWorldgen()
    {
        var pole = new ClimateCell(0, 0, 0.9946, -19.06, 0.14, 0, 48.5);
        Assert.Equal(-52.32, Map().UsualCelsius(pole, 0.5 / 12), 2);
    }

    [Fact]
    public void CoolsTheWaterMostLateInWinter()
    {
        var map = Map();
        Assert.Equal(13.6, Year.MinBy(day => map.SeaSurfaceCelsius(X, Z, day)), 1);
    }

    [Fact]
    public void WarmsTheWaterMostLateInSummer()
    {
        var map = Map();
        Assert.Equal(67.6, Year.MaxBy(day => map.SeaSurfaceCelsius(X, Z, day)), 1);
    }
}
