using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class ZonalClimateTests
{
    private const double PolarEquator = 50000;
    private const double Centre = 512000;

    private static double Latitude(double z) => Math.Clamp((Centre - z) / PolarEquator, -1, 1);

    private static ZonalClimate Zonal(Func<double, double> celsiusByLatitude) =>
        new(Fixtures.Config().Belts, new Globe(Latitude, Fixtures.BlockMetres), (_, z, _) => celsiusByLatitude(Latitude(z)), 24, 1024000, Centre, PolarEquator);

    [Fact]
    public void WidensTheHadleyCellToTheVanillaWorldsContrast()
    {
        Assert.Equal(28.6, Zonal(latitude => 40 - 60 * Math.Abs(latitude)).HadleyDegrees(north: true, 0), 1);
    }

    [Fact]
    public void NarrowsTheHadleyCellWithASmallerContrast()
    {
        Assert.Equal(16.7, Zonal(latitude => 20 - 20 * Math.Abs(latitude)).HadleyDegrees(north: true, 0), 1);
    }

    [Fact]
    public void MeansTheTropicsTemperatureOverTheHadleyCell()
    {
        Assert.Equal(31, Zonal(latitude => 40 - 60 * Math.Abs(latitude)).TropicalCelsius(0), 0);
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(25, 31)]
    public void StandsTheTropicsUpperAirOnTheirMeanOrOnAWarmerLatitudesOwnAir(double degrees, double celsius)
    {
        Assert.Equal(celsius, Zonal(latitude => 40 - 60 * Math.Abs(latitude)).ConvectingCelsius(degrees, 0), 0);
    }

    [Fact]
    public void ReadsTheClimateAlongALatitude()
    {
        Assert.Equal(10, Zonal(latitude => 40 - 60 * Math.Abs(latitude)).CelsiusAt(north: false, -45, 0), 0);
    }
}
