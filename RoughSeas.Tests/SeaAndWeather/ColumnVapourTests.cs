using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class ColumnVapourTests
{
    private const double Sea = ConvectionPlace.Sea;
    private const double Grams = ConvectionPlace.Grams;
    private const double FootCelsius = 15, Kilometre = 1000;
    private const double Low = 1500, Middle = 4000, High = 8000;

    private static readonly ColumnVapour Column = ConvectionPlace.Overhead.VapourOver(Sea, FootCelsius, aloftKelvin: 0, Kilometre);

    [Fact]
    public void HoldsVapourAsMoistAirDoesNearTheGroundAndLessAloft()
    {
        var held = Column.Holds / 2;

        Assert.True(Column.HumidityAt(Low, held) > Column.HumidityAt(Middle, held));
        Assert.True(Column.HumidityAt(Middle, held) > Column.HumidityAt(High, held));
    }

    [Fact]
    public void FillsFromTheGroundUpUntilItsUpperAirSaturatesToo()
    {
        var nearlyFull = 0.95 * Column.Holds;

        Assert.Equal(1, Column.HumidityAt(Low, nearlyFull), 6);
        Assert.True(Column.HumidityAt(High, nearlyFull) > Column.HumidityAt(High, Column.Holds / 2));
        Assert.Equal(1, Column.HumidityAt(High, Column.Holds), 6);
    }

    [Fact]
    public void HoldsNoMoreThanSaturatedAirOfItsOwnTemperatures()
    {
        Assert.All([Low, Middle, High], metres => Assert.Equal(1, Column.HumidityAt(metres, 2 * Column.Holds), 6));
    }

    [Fact]
    public void HoldsLessOnceItHasBeenLiftedAndCooled()
    {
        var cooled = ConvectionPlace.Overhead.VapourOver(Sea, FootCelsius - 5, aloftKelvin: 0, Kilometre);

        Assert.True(cooled.Holds < Column.Holds);
    }

    [Fact]
    public void SaturatesOverIceAtLessVapourThanOverWater()
    {
        const double buckIcePascalsAtMinus20 = 103.2;
        var ice = 0.622 * buckIcePascalsAtMinus20 / (Sea - 0.378 * buckIcePascalsAtMinus20);

        Assert.Equal(ice * Grams, Moisture.CloudSaturation(-20, Sea) * Grams, tolerance: 0.005);
        Assert.True(Moisture.CloudSaturation(-20, Sea) < Moisture.Saturation(-20, Sea));
        Assert.Equal(Moisture.Saturation(5, Sea), Moisture.CloudSaturation(5, Sea));
    }
}
